using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CaraChat.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CaraChat.Views.Workspaces;

/// <summary>
/// The command center: what Cara knows right now, in numbers she can defend.
///
/// Every figure on this page comes from an endpoint that counts rows. Nothing
/// here is estimated, projected or filled in with a placeholder — a dashboard
/// that shows a plausible number when the real one is unavailable is worse than
/// one that says it does not know, because the user cannot tell the difference.
/// When a read fails the tile says so.
/// </summary>
public sealed partial class HomeWorkspaceView : UserControl
{
    private CareerAgentApiClient? _api;
    private ShellViewModel? _shell;

    private readonly ObservableCollection<HomeStat> _stats = new();
    private readonly ObservableCollection<CareerJob> _picks = new();
    private readonly ObservableCollection<WorkerTask> _tasks = new();
    private readonly ObservableCollection<EvidenceGap> _gaps = new();

    /// <summary>
    /// Questions worth one click.
    ///
    /// Each one is phrased the way the user would say it, not as a command
    /// name — they go through the same planner as anything typed, so a phrasing
    /// that only works here would be a second, hidden interface.
    /// </summary>
    private static readonly string[] AskPrompts =
    {
        "What should I look at first today?",
        "What came in since yesterday?",
        "Why is my top match scored the way it is?",
        "Which of these are worth applying to this week?",
        "What is missing from my evidence?",
    };

    public HomeWorkspaceView()
    {
        InitializeComponent();
        StatTiles.ItemsSource = _stats;
        TopPicks.ItemsSource = _picks;
        WorkerTasks.ItemsSource = _tasks;
        TopGaps.ItemsSource = _gaps;
        AskChips.ItemsSource = AskPrompts;
    }

    public void Initialize(CareerAgentApiClient api, ShellViewModel shell)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        GreetingText.Text = Greeting();
        _ = LoadAsync();
    }

    /// <summary>Time of day only. Anything warmer here would be Cara's line to write.</summary>
    private static string Greeting()
    {
        var hour = DateTime.Now.Hour;
        return hour < 12 ? "Good morning" : hour < 18 ? "Good afternoon" : "Good evening";
    }

    public async Task LoadAsync()
    {
        if (_api is null) return;

        HomeLoadingRing.Visibility = Visibility.Visible;
        HomeLoadingRing.IsActive = true;
        HomeMessageBar.IsOpen = false;
        try
        {
            // One round trip each, in parallel: the page is five independent
            // reads and serialising them makes the whole board wait on the
            // slowest one.
            var boardTask = _api.BoardAsync();
            var jobsTask = _api.GetJobsAsync(limit: 100);
            var workerTask = _api.WorkerTasksAsync();
            var gapsTask = _api.GetEvidenceGapsAsync(limit: 6);

            await Task.WhenAll(boardTask, jobsTask, workerTask, gapsTask);

            var board = boardTask.Result;
            var jobs = jobsTask.Result;

            ShowStats(board, jobs);
            ShowPicks(jobs);
            ShowWorker(workerTask.Result);
            ShowGaps(gapsTask.Result);

            GreetingCaption.Text = board is null
                ? "Cara's backend is not answering, so these are the last numbers seen."
                : $"{board.TotalJobs} postings on file, {board.TotalClaims} claims of evidence, "
                  + $"updated {DateTime.Now:h:mm tt}.";

            if (board is null)
                Announce("Could not reach the backend. Nothing here is current.",
                         InfoBarSeverity.Warning);
        }
        finally
        {
            HomeLoadingRing.IsActive = false;
            HomeLoadingRing.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowStats(CareerBoard? board, IReadOnlyList<CareerJob> jobs)
    {
        _stats.Clear();
        if (board is null)
        {
            _stats.Add(new HomeStat
            {
                Label = "BOARD", Glyph = "\uE783", Value = "—",
                Caption = "The backend did not answer.",
            });
            return;
        }

        var scored = jobs.Count(job => job.Score.HasValue);
        var strong = jobs.Count(job => job.Score >= 0.75);
        var waiting = board.Count("AWAITING_REPLY", "RESPONSE", "INTERVIEW");
        var verified = board.Claims.TryGetValue("VERIFIED", out var v) ? v : 0;

        _stats.Add(new HomeStat
        {
            Label = "IN INVENTORY", Glyph = "\uE71D", Value = board.TotalJobs.ToString("N0"),
            Caption = scored > 0 ? $"{scored:N0} of them scored" : "none scored yet",
        });
        _stats.Add(new HomeStat
        {
            Label = "STRONG MATCHES", Glyph = "\uE735", Value = strong.ToString("N0"),
            Caption = "scoring 75% or better",
        });
        _stats.Add(new HomeStat
        {
            Label = "APPLIED", Glyph = "\uE8FB", Value = board.TotalApplications.ToString("N0"),
            Caption = waiting > 0 ? $"{waiting} awaiting a reply" : "none awaiting a reply",
        });
        _stats.Add(new HomeStat
        {
            Label = "NEEDS REVIEW", Glyph = "\uE7BA", Value = board.Count("REVIEW_REQUIRED").ToString("N0"),
            Caption = board.PendingApprovals > 0
                ? $"{board.PendingApprovals} approvals pending"
                : "nothing waiting on your approval",
        });
        _stats.Add(new HomeStat
        {
            Label = "EVIDENCE", Glyph = "\uE9D9", Value = board.TotalClaims.ToString("N0"),
            Caption = board.HasResume
                ? $"{verified:N0} verified against your résumé"
                : "no résumé imported yet",
        });
    }

    private void ShowPicks(IReadOnlyList<CareerJob> jobs)
    {
        _picks.Clear();
        // Applied and closed postings are deliberately out: the point of this
        // list is what to do next, and a job already applied to reappearing in
        // top picks is the exact confusion this replaced.
        var open = jobs
            .Where(job => job.Score.HasValue)
            .Where(job => !job.State.Equals("APPLIED", StringComparison.OrdinalIgnoreCase)
                          && !job.State.Equals("AWAITING_REPLY", StringComparison.OrdinalIgnoreCase)
                          && !job.State.Equals("CLOSED", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(job => job.Score)
            .Take(6);

        foreach (var job in open) _picks.Add(job);
        TopPicksEmpty.Visibility = _picks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowWorker(IReadOnlyList<WorkerTask> tasks)
    {
        _tasks.Clear();
        foreach (var task in tasks.Take(6)) _tasks.Add(task);
        WorkerEmpty.Visibility = _tasks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowGaps(IReadOnlyList<EvidenceGap> gaps)
    {
        _gaps.Clear();
        foreach (var gap in gaps.Take(6)) _gaps.Add(gap);
        GapsEmpty.Visibility = _gaps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Announce(string message, InfoBarSeverity severity)
    {
        HomeMessageBar.Message = message;
        HomeMessageBar.Severity = severity;
        HomeMessageBar.IsOpen = true;
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = LoadAsync();

    private void AskChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string prompt }) _shell?.AskCara(prompt);
    }

    private void OpenJobs_Click(object sender, RoutedEventArgs e)
    {
        if (_shell is not null) _shell.ActiveWorkspace = WorkspaceId.Jobs;
    }

    private void OpenSources_Click(object sender, RoutedEventArgs e)
    {
        if (_shell is not null) _shell.ActiveWorkspace = WorkspaceId.Sources;
    }

    private void OpenEvidence_Click(object sender, RoutedEventArgs e)
    {
        if (_shell is not null) _shell.ActiveWorkspace = WorkspaceId.Evidence;
    }
}
