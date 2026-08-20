using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CaraChat.Mvvm;

public enum LoadState
{
    Idle,
    Loading,
    Ready,
    Empty,
    Error,
}

/// <summary>
/// One workspace's data plus the reason it is not showing data.
///
/// Every surface in this application has to answer four questions honestly —
/// nothing asked for yet, working, nothing there, or broken — and the difference
/// between "no jobs exist" and "your filters matched nothing" and "the backend
/// is down" is the difference between a useful screen and a blank one. Holding
/// that in one place stops each view from inventing its own Visibility juggling.
///
/// <see cref="LoadAsync"/> also serialises reloads: switching workspaces quickly
/// otherwise lets a slow first response land after a fast second one and
/// overwrite it.
/// </summary>
public sealed class AsyncLoad<T> : ObservableObject
{
    private LoadState _state = LoadState.Idle;
    private T? _value;
    private string _error = "";
    private CancellationTokenSource? _inFlight;

    public LoadState State
    {
        get => _state;
        private set
        {
            if (!SetProperty(ref _state, value)) return;
            OnPropertyChanged(nameof(IsLoading));
            OnPropertyChanged(nameof(IsReady));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(HasError));
        }
    }

    public T? Value
    {
        get => _value;
        private set => SetProperty(ref _value, value);
    }

    /// <summary>The server's own message where there is one. Never a stack trace.</summary>
    public string Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    public bool IsLoading => State == LoadState.Loading;
    public bool IsReady => State == LoadState.Ready;
    public bool IsEmpty => State == LoadState.Empty;
    public bool HasError => State == LoadState.Error;

    /// <summary>
    /// Run <paramref name="fetch"/>, cancelling any load still in flight.
    /// <paramref name="isEmpty"/> decides whether a successful result should be
    /// rendered as an empty state rather than as data.
    /// </summary>
    public async Task LoadAsync(Func<CancellationToken, Task<T>> fetch,
                                Func<T, bool>? isEmpty = null)
    {
        var previous = _inFlight;
        var cancellation = new CancellationTokenSource();
        _inFlight = cancellation;
        previous?.Cancel();
        previous?.Dispose();

        State = LoadState.Loading;
        Error = "";
        try
        {
            var result = await fetch(cancellation.Token);
            if (cancellation.IsCancellationRequested) return;
            Value = result;
            State = (isEmpty ?? DefaultIsEmpty)(result) ? LoadState.Empty : LoadState.Ready;
        }
        catch (OperationCanceledException)
        {
            // A newer load owns the state now.
        }
        catch (Exception ex)
        {
            if (cancellation.IsCancellationRequested) return;
            Error = ex.Message;
            State = LoadState.Error;
        }
    }

    public void Reset()
    {
        var previous = _inFlight;
        _inFlight = null;
        previous?.Cancel();
        previous?.Dispose();
        Value = default;
        Error = "";
        State = LoadState.Idle;
    }

    private static bool DefaultIsEmpty(T value) => value switch
    {
        null => true,
        System.Collections.ICollection collection => collection.Count == 0,
        IEnumerable<object> sequence => !System.Linq.Enumerable.Any(sequence),
        _ => false,
    };
}
