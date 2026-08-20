using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CaraChat.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CaraChat.Views.Workspaces;

public sealed partial class JobsWorkspaceView : UserControl
{
    private CareerAgentApiClient? _api;
    private ShellViewModel? _shell;
    private readonly ObservableCollection<CareerJob> _jobs = new();
    private JobDetailResult? _currentDetail;
    private string _mode = "strongest";

    public JobsWorkspaceView()
    {
        InitializeComponent();
        WorkspaceJobList.ItemsSource = _jobs;
    }

    public void Initialize(CareerAgentApiClient api, ShellViewModel shell)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _ = LoadJobsAsync("strongest");
    }

    public async Task LoadJobsAsync(string mode = "strongest")
    {
        if (_api == null) return;

        _mode = mode;
        LoadingRing.Visibility = Visibility.Visible;
        LoadingRing.IsActive = true;
        try
        {
            List<CareerJob> result;
            if (mode == "remote")
            {
                result = await _api.GetJobsAsync(remoteOnly: true);
                result = result.OrderByDescending(j => j.Score ?? 0).ToList();
            }
            else if (mode == "all")
            {
                result = await _api.GetJobsAsync();
            }
            else // strongest
            {
                result = await _api.GetJobsAsync();
                result = result.OrderByDescending(j => j.Score ?? 0).ToList();
            }

            _jobs.Clear();
            foreach (var j in result) _jobs.Add(j);
            JobCountText.Text = $"{_jobs.Count} jobs";

            if (_jobs.Count > 0 && WorkspaceJobList.SelectedItem == null)
            {
                WorkspaceJobList.SelectedIndex = 0;
            }
        }
        finally
        {
            LoadingRing.IsActive = false;
            LoadingRing.Visibility = Visibility.Collapsed;
        }
    }

    private void StrongestFilter_Click(object sender, RoutedEventArgs e)
    {
        _ = LoadJobsAsync("strongest");
    }

    private void RemoteFilter_Click(object sender, RoutedEventArgs e)
    {
        _ = LoadJobsAsync("remote");
    }

    private void AllJobsFilter_Click(object sender, RoutedEventArgs e)
    {
        _ = LoadJobsAsync("all");
    }

    private async void WorkspaceJobList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (WorkspaceJobList.SelectedItem is not CareerJob job)
        {
            _shell?.ClearFocus();
            NoSelectionPlaceholder.Visibility = Visibility.Visible;
            DetailScrollViewer.Visibility = Visibility.Collapsed;
            return;
        }

        _shell?.SetFocus(FocusContext.ForJob(job.JobId, job.Company, job.Title));
        await LoadJobDetailAsync(job.JobId);
    }

    private async Task LoadJobDetailAsync(int jobId)
    {
        if (_api == null) return;
        var detail = await _api.GetJobDetailAsync(jobId);
        _currentDetail = detail;

        if (detail == null)
        {
            NoSelectionPlaceholder.Visibility = Visibility.Visible;
            DetailScrollViewer.Visibility = Visibility.Collapsed;
            return;
        }

        NoSelectionPlaceholder.Visibility = Visibility.Collapsed;
        DetailScrollViewer.Visibility = Visibility.Visible;

        DetailCompanyText.Text = detail.Job.Company;
        DetailTitleText.Text = detail.Job.Title;
        DetailLocationText.Text = detail.Job.Remote ? "Remote" : (string.IsNullOrWhiteSpace(detail.Job.Location) ? "Location unlisted" : detail.Job.Location);
        DetailCompensationText.Text = string.IsNullOrWhiteSpace(detail.Compensation) ? "" : detail.Compensation;
        DetailSeniorityText.Text = string.IsNullOrWhiteSpace(detail.Seniority) ? "" : $"Seniority: {detail.Seniority}";
        DetailApplicationText.Text = detail.ApplicationSummary;

        DetailScoreText.Text = detail.Job.Score.HasValue ? $"{detail.Job.Score.Value:P0}" : "Unscored";
        DetailBandText.Text = string.IsNullOrWhiteSpace(detail.Job.Band) ? "" : $"Band: {detail.Job.Band}";
        DetailStateText.Text = $"Status: {detail.Job.State.Replace('_', ' ')}";
        DetailSourceText.Text = $"Source: {detail.Job.Source}";

        RequiredSkillsItems.ItemsSource = detail.RequiredSkills.Count > 0 ? detail.RequiredSkills : new[] { "No specific skills listed" };
        DetailExcerptText.Text = string.IsNullOrWhiteSpace(detail.RawTextExcerpt) ? "No description available." : detail.RawTextExcerpt;
    }

    private void WorkspaceJobList_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer is null || args.Item is not CareerJob job) return;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
            args.ItemContainer, job.AutomationName);
    }

    private void MarkInterested_Click(object sender, RoutedEventArgs e)
        => _ = ActOnCurrentJobAsync("mark_interested", "Marked as interested.");

    /// <summary>
    /// Open the employer's own application page.
    ///
    /// This is the honest half of applying: Cara hands over the URL and records
    /// that it did. It does not mark the job applied, because opening a page is
    /// not submitting a form — the user may close the tab, or the ATS may reject
    /// the upload. Confirmation comes from the employer's acknowledgement email,
    /// which the Gmail worker reconciles against this job automatically.
    ///
    /// The recorded intent is not idle bookkeeping: it gives a confirmation from
    /// that employer in the next fortnight a deterministic reason to attach to
    /// *this* job rather than another opening at the same company.
    /// </summary>
    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_api is null || _currentDetail is null) return;

        ApplyButton.IsEnabled = false;
        try
        {
            var jobId = _currentDetail.Job.JobId;
            var outcome = await _api.StartApplicationAsync(jobId);
            if (outcome is null || !outcome.Ok)
            {
                Announce(outcome?.Error ?? "Could not start the application.",
                         InfoBarSeverity.Error);
                return;
            }

            if (string.IsNullOrWhiteSpace(outcome.ApplyUrl))
            {
                // No recorded URL. Say so plainly rather than opening nothing
                // and leaving the user to wonder whether it worked.
                Announce(outcome.Note, InfoBarSeverity.Warning);
                return;
            }

            var opened = await Windows.System.Launcher.LaunchUriAsync(
                new Uri(outcome.ApplyUrl));
            Announce(opened
                    ? "Opened the employer's application page. Cara will mark this " +
                      "applied when their confirmation email arrives."
                    : $"Could not open the browser. The application page is: {outcome.ApplyUrl}",
                opened ? InfoBarSeverity.Informational : InfoBarSeverity.Warning);

            await LoadJobDetailAsync(jobId);
        }
        finally
        {
            ApplyButton.IsEnabled = true;
        }
    }

    /// <summary>
    /// Records an application the user made themselves.
    ///
    /// Cara submits nothing — this is bookkeeping for something that already
    /// happened on the employer's own site. The wording on the button and in the
    /// confirmation both say so, because a control that reads as "apply for me"
    /// would misrepresent the one boundary this whole system is built around.
    /// </summary>
    private async void MarkApplied_Click(object sender, RoutedEventArgs e)
    {
        if (_currentDetail is null) return;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Record this application?",
            Content = $"This records that you applied to {_currentDetail.Job.Company} " +
                      "yourself. Cara does not submit applications — it only keeps " +
                      "track of the one you already sent.",
            PrimaryButtonText = "I applied",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        await ActOnCurrentJobAsync("mark_applied", "Recorded — that one is in your pipeline now.");
    }

    /// <summary>Run an action against the selected job and say what happened.</summary>
    private async Task ActOnCurrentJobAsync(string action, string success)
    {
        if (_api is null || _currentDetail is null) return;

        MarkInterestedButton.IsEnabled = false;
        MarkAppliedButton.IsEnabled = false;
        ApplyButton.IsEnabled = false;
        try
        {
            var jobId = _currentDetail.Job.JobId;
            var outcome = await _api.RunActionAsync(action, new { job_id = jobId });
            Announce(outcome.Ok ? success : outcome.Error,
                     outcome.Ok ? InfoBarSeverity.Success : InfoBarSeverity.Error);
            if (!outcome.Ok) return;

            // The state that changed is on screen — a stale card is how "I
            // already applied to Ping Identity" kept showing up in top picks.
            await LoadJobDetailAsync(jobId);
            await LoadJobsAsync(_mode);
            SelectJob(jobId);
        }
        finally
        {
            MarkInterestedButton.IsEnabled = true;
            MarkAppliedButton.IsEnabled = true;
            ApplyButton.IsEnabled = true;
        }
    }

    private void SelectJob(int jobId)
    {
        var match = _jobs.FirstOrDefault(job => job.JobId == jobId);
        if (match is not null) WorkspaceJobList.SelectedItem = match;
    }

    private void Announce(string message, InfoBarSeverity severity)
    {
        ActionResultBar.Message = message;
        ActionResultBar.Severity = severity;
        ActionResultBar.IsOpen = true;
    }
}
