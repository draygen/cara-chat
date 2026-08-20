using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CaraChat.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CaraChat.Views.Workspaces;

public sealed partial class PreferencesWorkspaceView : UserControl
{
    private CareerAgentApiClient? _api;
    private ShellViewModel? _shell;

    private readonly ObservableCollection<PreferenceItem> _preferences = new();

    public PreferencesWorkspaceView()
    {
        InitializeComponent();
        PreferencesList.ItemsSource = _preferences;
    }

    public void Initialize(CareerAgentApiClient api, ShellViewModel shell)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _ = LoadPreferencesAsync();
    }

    public async Task LoadPreferencesAsync()
    {
        if (_api == null) return;
        LoadingRing.Visibility = Visibility.Visible;
        LoadingRing.IsActive = true;
        try
        {
            var prefs = await _api.GetPreferencesAsync();
            _preferences.Clear();
            foreach (var p in prefs) _preferences.Add(p);
        }
        finally
        {
            LoadingRing.IsActive = false;
            LoadingRing.Visibility = Visibility.Collapsed;
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = LoadPreferencesAsync();
}
