using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CaraChat.Mvvm;

/// <summary>
/// The smallest useful INotifyPropertyChanged base.
///
/// Deliberately hand-rolled rather than taken from CommunityToolkit.Mvvm: the
/// whole MVVM surface this application needs is this file plus
/// <see cref="RelayCommand"/> and <see cref="AsyncLoad{T}"/>. Adding a source
/// generator and a package restore for ~150 lines would buy nothing and would
/// change the publish step the UI-automation harness depends on.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>Assign and notify only when the value actually changed.</summary>
    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
