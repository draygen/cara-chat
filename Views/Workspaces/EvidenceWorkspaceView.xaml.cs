using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CaraChat.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CaraChat.Views.Workspaces;

public sealed partial class EvidenceWorkspaceView : UserControl
{
    private CareerAgentApiClient? _api;
    private ShellViewModel? _shell;

    private readonly ObservableCollection<EvidenceGap> _gaps = new();
    private readonly ObservableCollection<EvidenceClaim> _claims = new();

    public EvidenceWorkspaceView()
    {
        InitializeComponent();
        GapsList.ItemsSource = _gaps;
        ClaimsList.ItemsSource = _claims;
    }

    public void Initialize(CareerAgentApiClient api, ShellViewModel shell)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _ = LoadEvidenceAsync();
    }

    public async Task LoadEvidenceAsync()
    {
        if (_api == null) return;
        LoadingRing.Visibility = Visibility.Visible;
        LoadingRing.IsActive = true;
        try
        {
            var gaps = await _api.GetEvidenceGapsAsync();
            var claims = await _api.GetClaimsAsync();

            _gaps.Clear();
            foreach (var g in gaps) _gaps.Add(g);

            _claims.Clear();
            foreach (var c in claims) _claims.Add(c);
        }
        finally
        {
            LoadingRing.IsActive = false;
            LoadingRing.Visibility = Visibility.Collapsed;
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = LoadEvidenceAsync();
}
