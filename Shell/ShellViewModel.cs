using System;
using System.Collections.Generic;
using System.Linq;
using CaraChat.Mvvm;

namespace CaraChat.Shell;

/// <summary>
/// Navigation state, the currently selected object, and the status strip.
///
/// This is the only place that knows which workspace is active and what the user
/// is looking at. Workspaces publish their selection here; the Cara panel reads
/// it. They never talk to each other directly, so adding a workspace never means
/// touching the chat.
/// </summary>
public sealed class ShellViewModel : ObservableObject
{
    private WorkspaceId _activeWorkspace = WorkspaceId.Chat;
    private FocusContext? _focus;
    private double _dockWidth = ShellSettings.LoadDockWidth();
    private bool _isDockOpen = true;

    private string _backendStatus = "connecting…";
    private string _modelStatus = "checking model…";
    private string _dataStatus = "checking career data…";

    public IReadOnlyList<NavItem> NavItems { get; } = NavItem.Default();

    public ShellViewModel()
    {
        SelectWorkspaceCommand = new RelayCommand(parameter =>
        {
            if (parameter is NavItem item && item.IsAvailable) ActiveWorkspace = item.Id;
        });
        ClearFocusCommand = new RelayCommand(_ => ClearFocus());
    }

    public RelayCommand SelectWorkspaceCommand { get; }
    public RelayCommand ClearFocusCommand { get; }

    // ── navigation ────────────────────────────────────────────────────────────

    public WorkspaceId ActiveWorkspace
    {
        get => _activeWorkspace;
        set
        {
            if (!SetProperty(ref _activeWorkspace, value)) return;
            OnPropertyChanged(nameof(IsChatFullWidth));
            WorkspaceChanged?.Invoke(this, value);
        }
    }

    public event EventHandler<WorkspaceId>? WorkspaceChanged;

    /// <summary>
    /// Chat is not a second copy of the panel — it is the same panel given the
    /// whole window. That keeps one conversation, one voice pipeline and one set
    /// of automation ids, and it means selecting "Chat" cannot regress the
    /// experience that existed before the shell.
    /// </summary>
    public bool IsChatFullWidth => ActiveWorkspace == WorkspaceId.Chat;

    public NavItem? SelectedNavItem
    {
        get => NavItems.FirstOrDefault(item => item.Id == ActiveWorkspace);
        set { if (value is not null && value.IsAvailable) ActiveWorkspace = value.Id; }
    }

    /// <summary>
    /// A workspace asking Cara something on the user's behalf.
    ///
    /// The workspace does not hold a reference to the chat panel — it says what
    /// it wants asked and the shell routes it. That is what keeps a new
    /// workspace from having to know the conversation exists.
    /// </summary>
    public event EventHandler<string>? PromptRequested;

    /// <summary>Send a question to Cara, opening the dock so the answer is visible.</summary>
    public void AskCara(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return;
        IsDockOpen = true;
        PromptRequested?.Invoke(this, prompt);
    }

    // ── the object the user is looking at ─────────────────────────────────────

    public FocusContext? Focus
    {
        get => _focus;
        private set
        {
            if (!SetProperty(ref _focus, value)) return;
            OnPropertyChanged(nameof(HasFocus));
            OnPropertyChanged(nameof(FocusChipText));
        }
    }

    public bool HasFocus => Focus is not null;
    public string FocusChipText => Focus?.ChipText ?? "";

    /// <summary>Publish a selection. Invalid focus is dropped, never guessed at.</summary>
    public void SetFocus(FocusContext? context)
        => Focus = context is { IsValid: true } ? context : null;

    public void ClearFocus() => Focus = null;

    // ── the Cara dock ─────────────────────────────────────────────────────────

    public double DockWidth
    {
        get => _dockWidth;
        set
        {
            var clamped = ShellSettings.Clamp(value);
            if (SetProperty(ref _dockWidth, clamped)) ShellSettings.SaveDockWidth(clamped);
        }
    }

    public bool IsDockOpen
    {
        get => _isDockOpen;
        set => SetProperty(ref _isDockOpen, value);
    }

    public void ToggleDock() => IsDockOpen = !IsDockOpen;

    // ── status strip ──────────────────────────────────────────────────────────

    public string BackendStatus
    {
        get => _backendStatus;
        set => SetProperty(ref _backendStatus, value);
    }

    public string ModelStatus
    {
        get => _modelStatus;
        set => SetProperty(ref _modelStatus, value);
    }

    public string DataStatus
    {
        get => _dataStatus;
        set => SetProperty(ref _dataStatus, value);
    }
}
