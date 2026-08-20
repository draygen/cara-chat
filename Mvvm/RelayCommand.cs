using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace CaraChat.Mvvm;

/// <summary>A synchronous command over a plain delegate.</summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => _execute(parameter);
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// An async command that refuses to run concurrently with itself.
///
/// <see cref="IsRunning"/> exists so a view can show a busy state without every
/// call site inventing its own flag, and re-entrancy is blocked here rather than
/// in each handler — double-invoking a deterministic mutation (a state
/// transition, a preference write) because a button was clicked twice is a real
/// bug, not a cosmetic one.
/// </summary>
public sealed class AsyncRelayCommand : ObservableObject, ICommand
{
    private readonly Func<object?, CancellationToken, Task> _execute;
    private readonly Func<object?, bool>? _canExecute;
    private CancellationTokenSource? _cancellation;
    private bool _isRunning;
    private string _lastError = "";

    public AsyncRelayCommand(Func<object?, CancellationToken, Task> execute,
                             Func<object?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
        : this((_, _) => execute(), canExecute is null ? null : _ => canExecute())
    {
    }

    public event EventHandler? CanExecuteChanged;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value)) RaiseCanExecuteChanged();
        }
    }

    public bool CanExecute(object? parameter)
        => !IsRunning && (_canExecute?.Invoke(parameter) ?? true);

    /// <summary>
    /// ICommand's fire-and-forget entry point.
    ///
    /// This is `async void`, so an exception escaping here does not fault a task
    /// anyone awaits — it reaches the dispatcher and takes the process down. A
    /// failed command must cost the command.
    /// </summary>
    public async void Execute(object? parameter)
    {
        try
        {
            await ExecuteAsync(parameter);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Faulted?.Invoke(this, ex);
        }
    }

    /// <summary>The message from the last failed run, for a view to surface.</summary>
    public string LastError
    {
        get => _lastError;
        private set => SetProperty(ref _lastError, value);
    }

    /// <summary>Raised instead of crashing when a run throws.</summary>
    public event EventHandler<Exception>? Faulted;

    public async Task ExecuteAsync(object? parameter)
    {
        // Claim the slot before the first await. Commands run on the UI thread,
        // so setting IsRunning here closes the window where two clicks both pass
        // CanExecute and the second replaces the first's cancellation source.
        if (!CanExecute(parameter)) return;
        IsRunning = true;
        LastError = "";
        var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        try
        {
            await _execute(parameter, cancellation.Token);
        }
        catch (OperationCanceledException) { }
        finally
        {
            IsRunning = false;
            // Dispose the source this run owns, never whichever one is current:
            // Cancel() may be racing, and disposing out from under it throws.
            if (ReferenceEquals(_cancellation, cancellation)) _cancellation = null;
            cancellation.Dispose();
        }
    }

    /// <summary>Abandon the in-flight run. Used when a view is deactivated.</summary>
    public void Cancel()
    {
        try
        {
            _cancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The run it belonged to has already finished. Nothing to abandon.
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
