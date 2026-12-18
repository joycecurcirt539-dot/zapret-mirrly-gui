using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using ZapretMirrlyGUI.Services;
using ZapretMirrlyGUI.ViewModels;

namespace ZapretMirrlyGUI.Pages;

public sealed partial class DashboardPage : Page
{
    public DashboardViewModel ViewModel { get; } = new();
    private bool _isFirstLoad = true;
    private Storyboard? _pulseStoryboard;

    public DashboardPage()
    {
        InitializeComponent();
        Loaded += DashboardPage_Loaded;
        Unloaded += DashboardPage_Unloaded;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.LaunchLogText))
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                LogScrollViewer.ChangeView(null, LogScrollViewer.ScrollableHeight, null, true);
            });
        }
        else if (e.PropertyName == nameof(ViewModel.IsRunning))
        {
            DispatcherQueue.TryEnqueue(SyncStatusPulse);
        }
    }

    private void DashboardPage_Loaded(object sender, RoutedEventArgs e)
    {
        LocalizationService.ApplyToTree(this);
        ViewModel.OnLoaded();
        SyncStatusPulse();

        if (_isFirstLoad)
        {
            _isFirstLoad = false;
            AnimationHelper.AnimateElementEntrance(DashboardTopHeaderGrid, 0, -10, 0.99, 180, 0);
            AnimationHelper.AnimateElementEntrance(MonitorCard, -12, 0, 0.985, 200, 20);
            AnimationHelper.AnimateElementEntrance(LaunchLogCard, 0, 10, 0.985, 210, 50);
            AnimationHelper.AnimateElementEntrance(StrategyCard, 12, 0, 0.985, 200, 30);
            AnimationHelper.AnimateElementEntrance(ArgumentsCard, 12, 0, 0.985, 210, 60);
        }
    }

    private void DashboardPage_Unloaded(object sender, RoutedEventArgs e)
    {
        _pulseStoryboard?.Stop();
        StatusBadgeBox.Opacity = 1.0;
        ViewModel.OnUnloaded();
    }

    private void SyncStatusPulse()
    {
        if (ViewModel.IsRunning && IsLoaded && AccessibilityService.AreAnimationsEnabled())
        {
            _pulseStoryboard ??= AnimationHelper.CreateStatusPulseStoryboard(StatusBadgeBox);
            _pulseStoryboard.Begin();
        }
        else
        {
            _pulseStoryboard?.Stop();
            StatusBadgeBox.Opacity = 1.0;
        }
    }

    private void CopyLogButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.CopyLogCommand.Execute(null);
        if (!string.IsNullOrEmpty(ViewModel.LaunchLogText))
        {
            AnimationHelper.FlashCopyConfirmationAsync(CopyLogIcon);
            AccessibilityService.Announce(CopyLogButton, LocalizationService.T("Журнал запуска скопирован.", "Launch log copied."));
        }
    }

    private void CopyArgsButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.CopyArgsCommand.Execute(null);
        if (!string.IsNullOrEmpty(ViewModel.PresetArgumentsText))
        {
            AnimationHelper.FlashCopyConfirmationAsync(CopyArgsIcon);
            AccessibilityService.Announce(CopyArgsButton, LocalizationService.T("Аргументы командной строки скопированы.", "Command-line arguments copied."));
        }
    }
}
