using System;
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using ZapretMirrlyGUI.Services;
using ZapretMirrlyGUI.ViewModels;

namespace ZapretMirrlyGUI.Pages;

public sealed partial class TgWsProxyPage : Page
{
    public TgWsProxyViewModel ViewModel { get; } = new();
    private bool _isFirstLoad = true;
    private Storyboard? _pulseStoryboard;

    public TgWsProxyPage()
    {
        InitializeComponent();
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        Loaded += TgWsProxyPage_Loaded;
        Unloaded += TgWsProxyPage_Unloaded;
        AdvancedDpiExpander.Expanding += async (s, e) =>
        {
            await System.Threading.Tasks.Task.Delay(120);
            DispatcherQueue.TryEnqueue(() =>
                TgRightScrollViewer?.ChangeView(null, TgRightScrollViewer.ScrollableHeight, null, false));
        };
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.LaunchLogText))
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                LogScrollViewer?.ChangeView(null, LogScrollViewer.ScrollableHeight, null, true);
            });
        }
        else if (e.PropertyName == nameof(ViewModel.IsRunning))
        {
            DispatcherQueue.TryEnqueue(SyncStatusPulse);
        }
    }

    private void TgWsProxyPage_Loaded(object sender, RoutedEventArgs e)
    {
        LocalizationService.ApplyToTree(this);
        SyncStatusPulse();

        if (_isFirstLoad)
        {
            _isFirstLoad = false;
            AnimationHelper.AnimateElementEntrance(TgHeaderGrid, 0, -10, 0.99, 180, 0);
            AnimationHelper.AnimateElementEntrance(TgLeftMonitorPanel, -12, 0, 0.985, 200, 20);
            AnimationHelper.AnimateElementEntrance(TgLogCard, 0, 10, 0.985, 210, 50);
            AnimationHelper.AnimateElementEntrance(TgRightScrollViewer, 12, 0, 0.985, 200, 40);
        }
    }

    private void TgWsProxyPage_Unloaded(object sender, RoutedEventArgs e)
    {
        _pulseStoryboard?.Stop();
        StatusBadgeBox.Opacity = 1.0;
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

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.OnNavigatedTo();
        SyncStatusPulse();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _pulseStoryboard?.Stop();
        ViewModel.OnNavigatedFrom();
    }

    private async void SaveSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (await ViewModel.SaveAndApplyAsync())
        {
            AnimationHelper.ShowInlineBannerAsync(
                SaveStatusBanner,
                SaveStatusLabel,
                LocalizationService.T("Параметры mirrlyengine сохранены и применены", "mirrlyengine settings saved and applied"),
                isError: false);
        }
        else if (!string.IsNullOrEmpty(ViewModel.ErrorBannerText))
        {
            AnimationHelper.ShowInlineBannerAsync(SaveStatusBanner, SaveStatusLabel, ViewModel.ErrorBannerText, isError: true);
        }
    }

    private void ResetCacheButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.ArmOrResetCalibrationCache())
        {
            AnimationHelper.ShowInlineBannerAsync(
                SaveStatusBanner,
                SaveStatusLabel,
                LocalizationService.T("Кэш калибровки сброшен", "Calibration cache cleared"),
                isError: false);
        }
    }

    private void CopyLinkButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.CopyProxyLinkCommand.Execute(null);
        AnimationHelper.FlashCopyConfirmationAsync(CopyLinkIcon, "\uE71B");
        AccessibilityService.Announce(CopyLinkButton, LocalizationService.T("Ссылка скопирована", "Link copied"));
    }

    private void CopyLogButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.CopyLogCommand.Execute(null);
        if (!string.IsNullOrEmpty(ViewModel.LaunchLogText))
        {
            AnimationHelper.FlashCopyConfirmationAsync(CopyLogIcon);
            AccessibilityService.Announce(CopyLogButton, LocalizationService.T("Журнал скопирован", "Log copied"));
        }
    }
}
