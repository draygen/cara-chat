using System;
using System.Diagnostics;
using System.Threading.Tasks;
using CaraChat.Markdown;
using CaraChat.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.System;

namespace CaraChat;

/// <summary>
/// The application shell.
///
/// It owns three things and no more: which workspace is showing, the backend's
/// live state in the status strip, and how much room Cara gets. Everything the
/// conversation does lives in <see cref="Views.CaraPanel"/>, so adding a
/// workspace never means editing chat, and editing chat never means touching
/// navigation.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly CareerAgentApiClient _api = new(AppEnvironment.ApiUrl);
    private readonly ShellViewModel _shell = new();

    public MainWindow()
    {
        InitializeComponent();
        Title = "Cara · Career Agent";

        // Sleek frameless look: draw into the title bar, use our own strip,
        // and light caption buttons that read on the dark theme.
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarStrip);
        var tb = AppWindow.TitleBar;
        tb.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        tb.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        tb.ButtonForegroundColor = Microsoft.UI.Colors.White;
        tb.ButtonHoverForegroundColor = Microsoft.UI.Colors.White;
        tb.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF);

        ChatTypography.Scale = ShellSettings.LoadTextScale();
        ChatTypography.ScaleChanged += (_, _) =>
        {
            ShellSettings.SaveTextScale(ChatTypography.Scale);
            TextScaleText.Text = $"text {ChatTypography.Percent}%";
        };
        TextScaleText.Text = $"text {ChatTypography.Percent}%";

        Cara.Initialize(_api, _shell);
        Cara.DashboardRequested += (_, _) => OpenDashboard();
        Cara.ReconnectRequested += async (_, _) => await InitAsync();

        NavRail.ItemsSource = _shell.NavItems;
        NavRail.SelectedItem = _shell.SelectedNavItem;
        _shell.WorkspaceChanged += (_, _) => ApplyLayout();
        // A workspace asks; the shell decides where the question goes.
        _shell.PromptRequested += (_, prompt) => Cara.SendPrompt(prompt);
        // Anything that moves the dock has to move the columns with it. Watching
        // only navigation meant a command or a binding could change the shell's
        // mind while the layout kept the old one.
        _shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ShellViewModel.IsDockOpen)) ApplyLayout();
        };
        ApplyLayout();

        RootGrid.AddHandler(UIElement.KeyDownEvent,
            new KeyEventHandler(Shell_KeyDown), true);

        ContentRoot.Loaded += ContentRoot_Loaded;
        Closed += (_, _) => Cara.Shutdown();
        _ = InitAsync();
    }

    // ── layout ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Give the columns their widths for the current workspace.
    ///
    /// Chat gets the whole window rather than a second copy of the panel in the
    /// centre: re-parenting a live conversation is how you end up with two
    /// scroll positions, two audio players and two sets of automation ids for
    /// one thing.
    /// </summary>
    private void ApplyLayout()
    {
        bool chatFullWidth = _shell.IsChatFullWidth;
        bool dockVisible = chatFullWidth || _shell.IsDockOpen;

        WorkspaceHost.Visibility = chatFullWidth ? Visibility.Collapsed : Visibility.Visible;
        WorkspaceColumn.Width = chatFullWidth ? new GridLength(0) : new GridLength(1, GridUnitType.Star);

        Cara.Visibility = dockVisible ? Visibility.Visible : Visibility.Collapsed;
        CaraColumn.Width = !dockVisible
            ? new GridLength(0)
            : chatFullWidth
                ? new GridLength(1, GridUnitType.Star)
                : new GridLength(_shell.DockWidth);

        bool splitterVisible = dockVisible && !chatFullWidth;
        DockSplitter.Visibility = splitterVisible ? Visibility.Visible : Visibility.Collapsed;
        SplitterColumn.Width = splitterVisible ? new GridLength(6) : new GridLength(0);

        // Hiding Cara is meaningless when Cara is the workspace.
        DockToggleButton.IsEnabled = !chatFullWidth;
        DockToggleGlyph.Glyph = dockVisible ? "\uE8A0" : "\uE89F";
        DockToggleText.Text = dockVisible ? "Hide Cara" : "Show Cara";

        if (!chatFullWidth) ShowWorkspaceFor(_shell.ActiveWorkspace);
    }

    private Views.Workspaces.HomeWorkspaceView? _homeView;
    private Views.Workspaces.JobsWorkspaceView? _jobsView;
    private Views.Workspaces.PipelineWorkspaceView? _pipelineView;
    private Views.Workspaces.EvidenceWorkspaceView? _evidenceView;
    private Views.Workspaces.PreferencesWorkspaceView? _preferencesView;
    private Views.Workspaces.SourcesWorkspaceView? _sourcesView;

    private void ShowWorkspaceFor(WorkspaceId workspace)
    {
        switch (workspace)
        {
            case WorkspaceId.Home:
                _homeView ??= new Views.Workspaces.HomeWorkspaceView();
                _homeView.Initialize(_api, _shell);
                WorkspaceContent.Content = _homeView;
                WorkspacePlaceholder.Visibility = Visibility.Collapsed;
                WorkspaceContent.Visibility = Visibility.Visible;
                break;

            case WorkspaceId.Jobs:
                _jobsView ??= new Views.Workspaces.JobsWorkspaceView();
                _jobsView.Initialize(_api, _shell);
                WorkspaceContent.Content = _jobsView;
                WorkspacePlaceholder.Visibility = Visibility.Collapsed;
                WorkspaceContent.Visibility = Visibility.Visible;
                break;
            case WorkspaceId.Pipeline:
                _pipelineView ??= new Views.Workspaces.PipelineWorkspaceView();
                _pipelineView.Initialize(_api, _shell);
                WorkspaceContent.Content = _pipelineView;
                WorkspacePlaceholder.Visibility = Visibility.Collapsed;
                WorkspaceContent.Visibility = Visibility.Visible;
                break;
            case WorkspaceId.Evidence:
                _evidenceView ??= new Views.Workspaces.EvidenceWorkspaceView();
                _evidenceView.Initialize(_api, _shell);
                WorkspaceContent.Content = _evidenceView;
                WorkspacePlaceholder.Visibility = Visibility.Collapsed;
                WorkspaceContent.Visibility = Visibility.Visible;
                break;
            case WorkspaceId.Preferences:
                _preferencesView ??= new Views.Workspaces.PreferencesWorkspaceView();
                _preferencesView.Initialize(_api, _shell);
                WorkspaceContent.Content = _preferencesView;
                WorkspacePlaceholder.Visibility = Visibility.Collapsed;
                WorkspaceContent.Visibility = Visibility.Visible;
                break;
            case WorkspaceId.Sources:
            case WorkspaceId.System:
                _sourcesView ??= new Views.Workspaces.SourcesWorkspaceView();
                _sourcesView.Initialize(_api, _shell);
                WorkspaceContent.Content = _sourcesView;
                WorkspacePlaceholder.Visibility = Visibility.Collapsed;
                WorkspaceContent.Visibility = Visibility.Visible;
                break;
            default:
                WorkspaceContent.Content = null;
                WorkspaceContent.Visibility = Visibility.Collapsed;
                WorkspacePlaceholder.Visibility = Visibility.Visible;
                ShowPlaceholderFor(workspace);
                break;
        }
    }

    private void ShowPlaceholderFor(WorkspaceId workspace)
    {
        var item = _shell.SelectedNavItem;
        PlaceholderGlyph.Glyph = item?.Glyph ?? "\uE71D";
        PlaceholderTitle.Text = $"{item?.Label ?? workspace.ToString()} is not built yet";
        PlaceholderBody.Text =
            $"{item?.Hint ?? "This surface"} arrives in a later milestone. "
            + "Until then Cara can answer for it — ask on the right.";
    }


    private void NavRail_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NavRail.SelectedItem is NavItem { IsAvailable: true } item)
        {
            _shell.ActiveWorkspace = item.Id;
            return;
        }
        // A workspace that does not exist yet must not become the selection —
        // reverting here keeps the rail's selected row and the shell's state in
        // agreement instead of showing a highlight for a screen nobody can see.
        NavRail.SelectedItem = _shell.SelectedNavItem;
    }

    /// <summary>Give unavailable workspaces real disabled semantics, not just dim text.</summary>
    private void NavRail_ContainerContentChanging(ListViewBase sender,
                                                  ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer is ListViewItem container && args.Item is NavItem item)
        {
            container.IsEnabled = item.IsAvailable;
            container.IsTabStop = item.IsAvailable;
        }
    }

    private void DockToggle_Click(object sender, RoutedEventArgs e) => _shell.ToggleDock();

    private void DockSplitter_DragDelta(object sender,
                                        Microsoft.UI.Xaml.Controls.Primitives.DragDeltaEventArgs e)
    {
        // Cara owns the whole window in the Chat workspace, where its column is a
        // star width. Writing a pixel width into it there would pin it.
        if (_shell.IsChatFullWidth) return;
        // The splitter sits to the left of Cara, so dragging left widens it.
        _shell.DockWidth -= e.HorizontalChange;
        CaraColumn.Width = new GridLength(_shell.DockWidth);
    }

    private void Shell_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool control =
            (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                & Windows.UI.Core.CoreVirtualKeyStates.Down)
            == Windows.UI.Core.CoreVirtualKeyStates.Down;
        if (!control) return;

        switch (e.Key)
        {
            case (VirtualKey)0xBF: // Ctrl+/ — show or hide Cara
                if (!_shell.IsChatFullWidth)
                {
                    _shell.ToggleDock();
                    e.Handled = true;
                }
                break;
            case VirtualKey.L: // Ctrl+L — put the caret in the composer
                Cara.FocusInput();
                e.Handled = true;
                break;
            // Ctrl+= / Ctrl+- / Ctrl+0 — the size of the text you actually read.
            case (VirtualKey)0xBB: // '='
            case VirtualKey.Add:
                ChatTypography.Scale += ChatTypography.Step;
                e.Handled = true;
                break;
            case (VirtualKey)0xBD: // '-'
            case VirtualKey.Subtract:
                ChatTypography.Scale -= ChatTypography.Step;
                e.Handled = true;
                break;
            case VirtualKey.Number0:
            case VirtualKey.NumberPad0:
                ChatTypography.Scale = ChatTypography.DefaultScale;
                e.Handled = true;
                break;
        }
    }

    private void ContentRoot_Loaded(object sender, RoutedEventArgs e)
    {
        ContentRoot.Loaded -= ContentRoot_Loaded;
        PlayIntro();
    }

    /// <summary>Fade + gentle rise of the whole UI on launch.</summary>
    private void PlayIntro()
    {
        var tt = new TranslateTransform { Y = 14 };
        ContentRoot.RenderTransform = tt;
        var sb = new Storyboard();

        var fade = new DoubleAnimation { From = 0, To = 1, Duration = new Duration(TimeSpan.FromMilliseconds(480)) };
        Storyboard.SetTarget(fade, ContentRoot);
        Storyboard.SetTargetProperty(fade, "Opacity");

        var rise = new DoubleAnimation
        {
            From = 14, To = 0, Duration = new Duration(TimeSpan.FromMilliseconds(480)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(rise, tt);
        Storyboard.SetTargetProperty(rise, "Y");

        sb.Children.Add(fade);
        sb.Children.Add(rise);
        sb.Begin();
    }

    // ── backend state ─────────────────────────────────────────────────────────

    private async Task InitAsync()
    {
        if (!AppEnvironment.IsTestMode) EnsureServices();
        BackendHealth? health = await _api.HealthAsync();
        if (health?.Ok != true)
        {
            // Self-sufficient: spin up the WSL backend, then wait for it.
            SetStatus("starting Career Agent…", "waiting for local backend…",
                      Windows.UI.Color.FromArgb(0xFF, 0xD1, 0xA5, 0x4B)); // amber
            for (int i = 0; i < 20 && health?.Ok != true; i++)
            {
                await Task.Delay(1000);
                health = await _api.HealthAsync();
            }
        }

        bool ok = health?.Ok == true
            && string.Equals(health.App, "career-agent", StringComparison.OrdinalIgnoreCase);
        SetStatus(
            ok ? "connected · career data ready"
               : health?.Ok == true ? "port 8770 is not Career Agent"
               : "offline — Career Agent unavailable",
            ok ? $"{health!.ModelLabel} · {(health.Ollama ? (health.ModelLoaded ? "loaded" : "ready on demand") : "model offline")}"
               : "local model unavailable",
            ok ? Windows.UI.Color.FromArgb(0xFF, 0x5C, 0xA9, 0x6E)    // green
               : Windows.UI.Color.FromArgb(0xFF, 0xC9, 0x6B, 0x6B));  // muted red
        ToolTipService.SetToolTip(ModelText, ok ? health!.Model : null);

        var summary = ok ? await _api.SummaryAsync() : null;
        PipelineText.Text = summary?.Label ?? "career data unavailable";
        _shell.DataStatus = PipelineText.Text;

        await Cara.InitVoiceAsync();
        await Cara.RefreshThreadsAsync();
    }

    private void SetStatus(string status, string model, Windows.UI.Color dot)
    {
        StatusText.Text = status;
        ModelText.Text = model;
        StatusDot.Fill = new SolidColorBrush(dot);
        _shell.BackendStatus = status;
        _shell.ModelStatus = model;
    }

    /// <summary>Start only missing loopback services. Existing listeners are
    /// left alone; the health check separately verifies that 8770 is Career Agent.</summary>
    private static void EnsureServices()
    {
        StartWslService(
            8820,
            "exec ./voice_service/.venv/bin/python voice_service/kokoro_service.py --port 8820 --preload",
            "/tmp/cara_voice.log");
        StartWslService(
            8770,
            "exec ./.venv/bin/uvicorn careeragent.web.app:app --host 127.0.0.1 --port 8770",
            "/tmp/career_agent.log");
    }

    private static void StartWslService(int port, string command, string log)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "wsl.exe",
                Arguments = $"-d Ubuntu -e bash -lc \"ss -ltn 2>/dev/null | grep -q ':{port}' && exit 0; " +
                            $"cd /mnt/c/projects/career-agent && {command} >{log} 2>&1\"",
                CreateNoWindow = true,
                UseShellExecute = false,
            });
        }
        catch { /* status remains explicit when WSL is unavailable */ }
    }

    private async void Reconnect_Click(object sender, RoutedEventArgs e) => await InitAsync();

    private void OpenDashboard()
    {
        try
        {
            Process.Start(new ProcessStartInfo($"{AppEnvironment.ApiUrl}/#chat")
            {
                UseShellExecute = true,
            });
        }
        catch { }
    }
}
