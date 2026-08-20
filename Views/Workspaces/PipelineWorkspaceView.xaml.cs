using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CaraChat.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CaraChat.Views.Workspaces;

public sealed partial class PipelineWorkspaceView : UserControl
{
    private CareerAgentApiClient? _api;
    private ShellViewModel? _shell;

    private readonly ObservableCollection<CareerJob> _discovered = new();
    private readonly ObservableCollection<CareerJob> _scored = new();
    private readonly ObservableCollection<CareerJob> _applied = new();
    private readonly ObservableCollection<CareerJob> _interviewing = new();

    public PipelineWorkspaceView()
    {
        InitializeComponent();
        DiscoveredList.ItemsSource = _discovered;
        ScoredList.ItemsSource = _scored;
        AppliedList.ItemsSource = _applied;
        InterviewList.ItemsSource = _interviewing;
    }

    public void Initialize(CareerAgentApiClient api, ShellViewModel shell)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _ = LoadPipelineAsync();
    }

    public async Task LoadPipelineAsync()
    {
        if (_api == null) return;
        LoadingRing.Visibility = Visibility.Visible;
        LoadingRing.IsActive = true;
        try
        {
            var jobs = await _api.GetJobsAsync(limit: 200);

            _discovered.Clear();
            _scored.Clear();
            _applied.Clear();
            _interviewing.Clear();

            foreach (var j in jobs)
            {
                var state = j.State.ToLowerInvariant();
                if (state.Contains("applied") || state.Contains("awaiting"))
                    _applied.Add(j);
                else if (state.Contains("interview") || state.Contains("offer"))
                    _interviewing.Add(j);
                else if (state.Contains("score") || state.Contains("shortlist") || state.Contains("draft"))
                    _scored.Add(j);
                else
                    _discovered.Add(j);
            }
        }
        finally
        {
            LoadingRing.IsActive = false;
            LoadingRing.Visibility = Visibility.Collapsed;
        }
    }

    private void JobList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListView lv && lv.SelectedItem is CareerJob job)
        {
            _shell?.SetFocus(FocusContext.ForJob(job.JobId, job.Company, job.Title));
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = LoadPipelineAsync();
}
