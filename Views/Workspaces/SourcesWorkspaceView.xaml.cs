using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CaraChat.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CaraChat.Views.Workspaces;

public sealed partial class SourcesWorkspaceView : UserControl
{
    private CareerAgentApiClient? _api;
    private ShellViewModel? _shell;

    private readonly ObservableCollection<WorkerTask> _tasks = new();
    private readonly ObservableCollection<WorkerActivityItem> _activities = new();
    private readonly ObservableCollection<SourceStatusItem> _sources = new();

    public SourcesWorkspaceView()
    {
        InitializeComponent();
        TasksList.ItemsSource = _tasks;
        ActivityList.ItemsSource = _activities;
        SourcesList.ItemsSource = _sources;
    }

    public void Initialize(CareerAgentApiClient api, ShellViewModel shell)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _ = LoadSourcesAsync();
    }

    public async Task LoadSourcesAsync()
    {
        if (_api == null) return;
        LoadingRing.Visibility = Visibility.Visible;
        LoadingRing.IsActive = true;
        try
        {
            var activityTask = _api.GetSchedulerActivityAsync();
            var sourcesTask = _api.GetDiscoveryStatusAsync();
            var backupTask = _api.GetBackupStatusAsync();
            await Task.WhenAll(activityTask, sourcesTask, backupTask);

            var activity = activityTask.Result;
            var sources = sourcesTask.Result;
            RenderBackup(backupTask.Result);

            if (activity.SchedulerAlive)
            {
                SchedulerLivenessText.Text = "Scheduler: Running";
                SchedulerLivenessText.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 78, 173, 104));
            }
            else
            {
                SchedulerLivenessText.Text = "Scheduler: Offline";
                SchedulerLivenessText.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 234, 161, 78));
            }

            _tasks.Clear();
            foreach (var t in activity.Tasks) _tasks.Add(t);

            _activities.Clear();
            foreach (var a in activity.RecentActivity) _activities.Add(a);

            _sources.Clear();
            foreach (var s in sources) _sources.Add(s);
        }
        finally
        {
            LoadingRing.IsActive = false;
            LoadingRing.Visibility = Visibility.Collapsed;
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = LoadSourcesAsync();

    /// <summary>Paint the Drive backup panel, including the honest empty states.
    ///
    /// A backup panel that shows nothing when the backend is unreachable would
    /// read as "no backups configured". It says so instead.</summary>
    private void RenderBackup(BackupStatus? status)
    {
        if (status == null)
        {
            BackupAuthText.Text = "Unavailable";
            BackupAuthText.Foreground = Brush("#8A909D");
            BackupLastSuccessText.Text = "Backend did not answer";
            BackupLastAttemptText.Text = "-";
            BackupFilenameText.Text = "-";
            BackupCadenceText.Text = "-";
            BackupActivityText.Text = "-";
            BackupFolderText.Text = "-";
            BackupErrorPanel.Visibility = Visibility.Collapsed;
            BackUpNowButton.IsEnabled = false;
            return;
        }

        BackupAuthText.Text = status.AuthorizationText;
        BackupAuthText.Foreground = Brush(status.AuthorizationColor);
        BackupLastSuccessText.Text = status.LastSuccessText;
        BackupLastAttemptText.Text = status.LastAttemptText;
        BackupFilenameText.Text = status.BackupNameText;
        BackupCadenceText.Text = string.IsNullOrWhiteSpace(status.Cadence) ? "-" : status.Cadence;
        BackupActivityText.Text = status.ActivityText;
        BackupFolderText.Text = string.IsNullOrWhiteSpace(status.FolderName)
            ? status.RetentionText
            : $"{status.FolderName} — {status.RetentionText}";

        BackupErrorPanel.Visibility = status.HasError ? Visibility.Visible : Visibility.Collapsed;
        BackupErrorText.Text = status.ErrorText;

        // Disabled while a backup is running: the backend refuses a concurrent
        // run anyway, and a button that silently does nothing is worse than one
        // that is visibly unavailable.
        BackUpNowButton.IsEnabled = status.Enabled && status.Supported && !status.Running;
        _backupTaskName = string.IsNullOrWhiteSpace(status.TaskName) ? "backup_drive" : status.TaskName;
    }

    private string _backupTaskName = "backup_drive";

    /// <summary>Run the backup through the ordinary manual task path.
    ///
    /// Deliberately <see cref="CareerAgentApiClient.RunWorkerTaskAsync"/> and not
    /// a backup-specific endpoint: the backup gets the same locking, the same
    /// audit attribution and the same activity ledger entry as every other
    /// scheduled task, rather than a privileged shortcut of its own.</summary>
    private async void BackUpNow_Click(object sender, RoutedEventArgs e)
    {
        if (_api == null) return;
        BackUpNowButton.IsEnabled = false;
        BackupRing.Visibility = Visibility.Visible;
        BackupRing.IsActive = true;
        BackupActivityText.Text = "Backing up now…";
        try
        {
            await _api.RunWorkerTaskAsync(_backupTaskName);
        }
        finally
        {
            BackupRing.IsActive = false;
            BackupRing.Visibility = Visibility.Collapsed;
            // Re-read rather than assume: the run may have been refused because
            // the scheduler already had the lock, and the panel should say so.
            await LoadSourcesAsync();
        }
    }

    private static Microsoft.UI.Xaml.Media.SolidColorBrush Brush(string hex)
    {
        var value = System.Convert.ToUInt32(hex.TrimStart('#'), 16);
        return new Microsoft.UI.Xaml.Media.SolidColorBrush(
            Windows.UI.Color.FromArgb(255, (byte)(value >> 16), (byte)(value >> 8), (byte)value));
    }
}
