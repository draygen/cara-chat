using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CaraChat.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace CaraChat.Views;

/// <summary>
/// Cara's conversation surface.
///
/// Lifted out of MainWindow when the shell was introduced. The behaviour is
/// unchanged on purpose — the same streaming contract, the same exact-payload
/// approval handling, the same one-clip-at-a-time playback — because the point
/// of the shell is to add surfaces around chat, not to renegotiate chat.
///
/// What is new is that the panel reads <see cref="ShellViewModel.Focus"/> and
/// sends it alongside the message, so asking "why isn't this scored higher"
/// while looking at a job means what it says.
/// </summary>
public sealed partial class CaraPanel : UserControl
{
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _ui =
        Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
    private readonly ObservableCollection<ChatMessage> _messages = new();
    private readonly ObservableCollection<CareerJob> _jobResults = new();
    private readonly ConversationSession _conversation = new();

    private readonly SemaphoreSlim _threadRefresh = new(1, 1);
    private int _threadSelection;
    private CareerAgentApiClient? _api;
    private ShellViewModel? _shell;
    private bool _busy;
    private bool _voiceAvailable;
    private VoiceStatus _voiceStatus = new();
    private bool _voiceEnabled = ShellSettings.LoadVoiceEnabled();
    private IReadOnlyList<PendingCareerAction> _pendingActions
        = Array.Empty<PendingCareerAction>();
    private SoundPlayer? _soundPlayer;
    private MemoryStream? _soundStream;
    private CancellationTokenSource? _speechCancellation;

    public CaraPanel()
    {
        InitializeComponent();
        MessagesList.ItemsSource = _messages;
        JobResultsList.ItemsSource = _jobResults;

        // Enter-to-send: register with handledEventsToo=true so we still receive
        // the Enter key even though a multi-line TextBox (AcceptsReturn=True) has
        // already class-handled it to insert a newline. A plain XAML KeyDown
        // handler never fires for Enter on such a TextBox.
        InputBox.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(InputBox_KeyDown), true);
    }

    /// <summary>Raised for shell-level concerns the chat header still surfaces.</summary>
    public event EventHandler? DashboardRequested;
    public event EventHandler? ReconnectRequested;

    private CareerAgentApiClient Api =>
        _api ?? throw new InvalidOperationException("CaraPanel was used before Initialize().");

    /// <summary>
    /// Wire the panel to the application's services. Called once by the shell;
    /// subscriptions live for the lifetime of the window, so there is no
    /// Loaded/Unloaded pairing to get wrong.
    /// </summary>
    public void Initialize(CareerAgentApiClient api, ShellViewModel shell)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _shell.PropertyChanged += Shell_PropertyChanged;
        RenderFocus();
    }

    public void Shutdown() => StopAudio();

    // ── selected-object context ───────────────────────────────────────────────

    private void Shell_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShellViewModel.Focus) or nameof(ShellViewModel.FocusChipText))
            RenderFocus();
    }

    private void RenderFocus()
    {
        var focus = _shell?.Focus;
        FocusChip.Visibility = focus is null ? Visibility.Collapsed : Visibility.Visible;
        FocusChipText.Text = focus?.ChipText ?? "";
    }

    private void ClearFocus_Click(object sender, RoutedEventArgs e) => _shell?.ClearFocus();

    // ── conversations ─────────────────────────────────────────────────────────

    /// <summary>
    /// Reload the conversation list.
    ///
    /// Serialized deliberately. Two refreshes can be in flight at once — startup
    /// races the first message the user sends — and because the list detaches its
    /// selection handler while it rebinds, interleaving them leaves the handler
    /// attached during a rebind. That fires a selection change nobody made, which
    /// re-points the active conversation mid-turn.
    /// </summary>
    public async Task RefreshThreadsAsync()
    {
        await _threadRefresh.WaitAsync();
        try
        {
            var threads = await Api.GetThreadsAsync();
            ThreadList.SelectionChanged -= ThreadList_SelectionChanged;
            try
            {
                ThreadList.ItemsSource = threads;
                foreach (var t in threads)
                    if (t.ThreadId == _conversation.CurrentThreadId)
                    {
                        ThreadList.SelectedItem = t;
                        break;
                    }
            }
            finally
            {
                ThreadList.SelectionChanged += ThreadList_SelectionChanged;
            }
        }
        finally
        {
            _threadRefresh.Release();
        }
    }

    public async Task InitVoiceAsync()
    {
        _voiceStatus = await Api.VoiceStatusAsync();
        _voiceAvailable = _voiceStatus.Available;
        VoiceToggle.IsEnabled = _voiceAvailable;
        VoiceToggle.IsChecked = _voiceAvailable && _voiceEnabled;
        UpdateVoiceButton();
    }

    private void NewChat_Click(object sender, RoutedEventArgs e)
    {
        StopAudio();
        _conversation.BeginNewChat();
        _messages.Clear();
        ClearTurnPanels();
        HeaderText.Text = "New chat";
        ThreadList.SelectedItem = null;
        InputBox.Focus(FocusState.Programmatic);
    }

    private void QuickPrompt_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string prompt }) SendPrompt(prompt);
    }

    private void OpenDashboard_Click(object sender, RoutedEventArgs e)
        => DashboardRequested?.Invoke(this, EventArgs.Empty);

    private void Reconnect_Click(object sender, RoutedEventArgs e)
        => ReconnectRequested?.Invoke(this, EventArgs.Empty);

    public void SendPrompt(string prompt)
    {
        if (_busy) return;
        InputBox.Text = prompt;
        InputBox.SelectionStart = prompt.Length;
        _ = SendAsync();
    }

    public void FocusInput() => InputBox.Focus(FocusState.Programmatic);

    private async void ThreadList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThreadList.SelectedItem is not ThreadInfo t) return;
        StopAudio();
        _conversation.AcceptThread(t.ThreadId);
        HeaderText.Text = t.Title;
        _messages.Clear();
        ClearTurnPanels();

        // Clicking one conversation and then another leaves two requests in
        // flight, and the slower one can land last. Only the newest selection is
        // allowed to write into the transcript.
        var selection = ++_threadSelection;
        var messages = await Api.GetThreadAsync(t.ThreadId);
        if (selection != _threadSelection) return;
        foreach (var m in messages)
            _messages.Add(m);
        ScrollToEnd();
    }

    /// <summary>
    /// Name the row for who is speaking, not for what they said.
    ///
    /// Without this the list row, its layout wrappers and the text block all
    /// carried the same name: a screen reader announced each reply three times,
    /// and no single element identified a message, which is exactly what both a
    /// person navigating by keyboard and a UI-automation query need.
    /// </summary>
    private void MessagesList_ContainerContentChanging(ListViewBase sender,
                                                       ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer is null) return;
        var speaker = args.Item is ChatMessage { IsUser: true } ? "Your message" : "Cara's reply";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(args.ItemContainer, speaker);
    }

    /// <summary>
    /// Picking a job from an answer points Cara at it.
    ///
    /// This is the same selected-object mechanism the workspaces use: the shell
    /// is told which object is in view, the chip shows it, and the next question
    /// carries the job's id rather than relying on the model to work out what
    /// "this one" meant.
    /// </summary>
    private void JobResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_shell is null) return;
        _shell.SetFocus(JobResultsList.SelectedItem is CareerJob job
            ? Shell.FocusContext.ForJob(job.JobId, job.Company, job.Title)
            : null);
    }

    /// <summary>One job, one automation identity — carried by the row.</summary>
    private void JobResultsList_ContainerContentChanging(ListViewBase sender,
                                                         ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer is null || args.Item is not CareerJob job) return;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
            args.ItemContainer, job.AutomationName);
    }

    private void InputBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && !InputExtensions.IsShiftKeyDown())
        {
            e.Handled = true;
            _ = SendAsync();
        }
    }

    private void Send_Click(object sender, RoutedEventArgs e) => _ = SendAsync();

    private void VoiceToggle_Click(object sender, RoutedEventArgs e)
    {
        _voiceEnabled = _voiceAvailable && VoiceToggle.IsChecked == true;
        ShellSettings.SaveVoiceEnabled(_voiceEnabled);
        if (!_voiceEnabled) StopAudio();
        UpdateVoiceButton();
    }

    // ── one turn ──────────────────────────────────────────────────────────────

    private async Task SendAsync(
        IReadOnlyList<PendingCareerAction>? confirmActions = null)
    {
        if (_busy) return;
        var text = InputBox.Text.Trim();
        if (text.Length == 0) return;
        StopAudio();
        InputBox.Text = "";
        SetBusy(true);

        _messages.Add(new ChatMessage { Role = "user", Text = text });
        var bubble = new ChatMessage { Role = "assistant", Text = "" };
        _messages.Add(bubble);
        ScrollToEnd();

        // Tokens arrive on a background HTTP thread in quick succession. Batching
        // them into one dispatcher pass per frame keeps a long reply from queuing
        // hundreds of individual UI updates, and the text that lands is identical.
        var finishedReply = new StringBuilder();
        var pendingTokens = new StringBuilder();
        var tokenGate = new object();
        bool flushQueued = false;

        try
        {
            var turn = await Api.StreamChatAsync(
                text, _conversation.CurrentThreadId, _conversation.SessionId,
                requestAudio: _voiceAvailable && _voiceEnabled,
                confirmActions: confirmActions,
                focus: _shell?.Focus,
                onThread: id => _ui.TryEnqueue(() => _conversation.AcceptThread(id)),
                onToken: tok =>
                {
                    bool queue;
                    lock (tokenGate)
                    {
                        // Both buffers are written under the same lock. The reply
                        // that gets spoken has to be exactly the text that was
                        // shown, and two separately-guarded accumulators is how
                        // that stops being true.
                        finishedReply.Append(tok);
                        pendingTokens.Append(tok);
                        queue = !flushQueued;
                        flushQueued = true;
                    }
                    if (!queue) return;
                    bool accepted = _ui.TryEnqueue(() =>
                    {
                        string batch;
                        lock (tokenGate)
                        {
                            batch = pendingTokens.ToString();
                            pendingTokens.Clear();
                            flushQueued = false;
                        }
                        if (batch.Length == 0) return;
                        bubble.Text += batch;
                        ScrollToEnd();
                    });
                    if (accepted) return;
                    // The dispatcher refused the work. Unlatch the gate so the
                    // next token tries again, instead of every remaining token
                    // silently queuing behind a flush that will never run.
                    lock (tokenGate) { flushQueued = false; }
                },
                onDone: err => _ui.TryEnqueue(() => { if (err != null) bubble.Text = $"⚠ {err}"; }));

            // Anything still buffered when the stream ends belongs on screen.
            string spokenText;
            lock (tokenGate)
            {
                if (pendingTokens.Length > 0)
                {
                    bubble.Text += pendingTokens.ToString();
                    pendingTokens.Clear();
                }
                flushQueued = false;
                spokenText = finishedReply.ToString();
            }
            ScrollToEnd();

            ApplyTurnResult(turn);
            if (_voiceEnabled && turn.Audio?.Available == true)
                await PlayAudioAsync(turn.Audio, spokenText);
            else if (_voiceEnabled && !string.IsNullOrWhiteSpace(turn.Audio?.Reason))
                ToolTipService.SetToolTip(VoiceToggle, $"Cara could not speak: {turn.Audio.Reason}");
        }
        catch (Exception ex)
        {
            bubble.Text = $"⚠ Could not reach Career Agent ({ex.Message}).";
        }

        await RefreshThreadsAsync();
        if (HeaderText.Text == "New chat")
            HeaderText.Text = Truncate(text, 60);
        SetBusy(false);
    }

    private void ApplyTurnResult(CareerTurnResult turn)
    {
        JobResultsList.SelectedItem = null;
        _jobResults.Clear();
        foreach (var job in turn.Jobs) _jobResults.Add(job);
        JobResultsPanel.Visibility = _jobResults.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        // Only things the user cares about. The action name behind a turn is a
        // developer's detail, and "get worklist" sitting next to the job strip
        // read as a stray label rather than as information.
        TurnStatusText.Text = turn.StateChanged ? "a saved setting changed" : "";

        _pendingActions = turn.PendingActions;
        ConfirmationPanel.Visibility = _pendingActions.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        // The change itself is spelled out in the reply directly above this bar.
        // Repeating the whole sentence here made the user read the same question
        // twice and left two places claiming to be the pending change.
        ConfirmationText.Text = _pendingActions.Count > 1
            ? $"Approve the {_pendingActions.Count} changes above?"
            : "Approve the change above?";
    }

    private async void ConfirmChange_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _pendingActions.Count == 0) return;
        var actions = _pendingActions.ToArray();
        _pendingActions = Array.Empty<PendingCareerAction>();
        ConfirmationPanel.Visibility = Visibility.Collapsed;
        InputBox.Text = "yes";
        await SendAsync(actions);
    }

    private void DeclineChange_Click(object sender, RoutedEventArgs e)
    {
        _pendingActions = Array.Empty<PendingCareerAction>();
        ConfirmationPanel.Visibility = Visibility.Collapsed;
        _messages.Add(new ChatMessage
        {
            Role = "assistant",
            Text = "Left your settings unchanged.",
        });
        ScrollToEnd();
    }

    private void ClearTurnPanels()
    {
        JobResultsList.SelectedItem = null;
        _jobResults.Clear();
        _pendingActions = Array.Empty<PendingCareerAction>();
        JobResultsPanel.Visibility = Visibility.Collapsed;
        ConfirmationPanel.Visibility = Visibility.Collapsed;
        TurnStatusText.Text = "";
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        SendButton.IsEnabled = !busy;
        if (!busy) InputBox.Focus(FocusState.Programmatic);
    }

    // ── voice ─────────────────────────────────────────────────────────────────

    private async Task PlayAudioAsync(VoiceAudio audio, string replyText)
    {
        StopAudio();
        var cancellation = new CancellationTokenSource();
        _speechCancellation = cancellation;
        try
        {
            var wav = await Api.GetSpeechAsync(audio, replyText, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();

            _soundStream = new MemoryStream(wav, writable: false);
            _soundPlayer = new SoundPlayer(_soundStream);
            _soundPlayer.Load();
            _soundPlayer.Play();
            ToolTipService.SetToolTip(VoiceToggle, "Cara is speaking · click to turn voice off");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            StopAudio();
            ToolTipService.SetToolTip(VoiceToggle, $"Cara could not speak: {ex.Message}");
        }
    }

    private void StopAudio()
    {
        _speechCancellation?.Cancel();
        _speechCancellation?.Dispose();
        _speechCancellation = null;
        _soundPlayer?.Stop();
        _soundPlayer?.Dispose();
        _soundPlayer = null;
        _soundStream?.Dispose();
        _soundStream = null;
    }

    private void UpdateVoiceButton()
    {
        if (!_voiceAvailable)
        {
            VoiceGlyph.Glyph = "\uE198";
            VoiceToggleText.Text = "No voice";
            ToolTipService.SetToolTip(VoiceToggle, "Start the Career Agent voice service to enable Cara");
            return;
        }

        bool on = _voiceEnabled && VoiceToggle.IsChecked == true;
        VoiceGlyph.Glyph = on ? "\uE995" : "\uE198";
        VoiceToggleText.Text = on ? $"{_voiceStatus.Voice} on" : "Voice off";
        ToolTipService.SetToolTip(VoiceToggle,
            on ? $"Cara speaks with {_voiceStatus.Label}" : "Click to hear Cara's replies");
    }

    private void ScrollToEnd()
    {
        if (_messages.Count > 0)
            MessagesList.ScrollIntoView(_messages[^1]);
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}

internal static class InputExtensions
{
    public static bool IsShiftKeyDown() =>
        (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
            & Windows.UI.Core.CoreVirtualKeyStates.Down) == Windows.UI.Core.CoreVirtualKeyStates.Down;
}
