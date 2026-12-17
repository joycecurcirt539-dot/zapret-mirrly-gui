using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using ZapretMirrlyGUI.Services;

namespace ZapretMirrlyGUI.ViewModels;

public partial class DashboardViewModel : ObservableObject
{
    private readonly DispatcherTimer _autoMetricsTimer;
    private readonly DispatcherTimer _autoApplyCountdownTimer;
    private int _countdownSeconds = 5;
    private bool _isMeasuring = false;
    private bool _isLoadingPresets = false;
    private string _runningPreset = "";
    private readonly DispatcherQueue? _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

    [ObservableProperty] private List<string> _presets = new();
    [ObservableProperty] private string _selectedPreset = "";
    [ObservableProperty] private string _presetArgumentsText = "";
    [ObservableProperty] private string _launchLogText = "";
    [ObservableProperty] private bool _isRunning = false;
    [ObservableProperty] private string _statusTitle = "";
    [ObservableProperty] private string _serviceNote = "";
    [ObservableProperty] private string _actionButtonText = "";
    [ObservableProperty] private bool _isActionButtonEnabled = true;
    [ObservableProperty] private bool _isProgressRingActive = false;
    [ObservableProperty] private Visibility _progressRingVisibility = Visibility.Collapsed;
    [ObservableProperty] private Visibility _presetRestartBannerVisibility = Visibility.Collapsed;

    [ObservableProperty] private Brush _statusBadgeBg = ThemeTokens.GetBrush("StatusNeutralBgBrush");
    [ObservableProperty] private Brush _statusBadgeBorder = ThemeTokens.GetBrush("StatusNeutralBorderBrush");
    [ObservableProperty] private Brush _statusIconFg = ThemeTokens.GetBrush("StatusNeutralBrush");
    [ObservableProperty] private string _statusIndicatorIconGlyph = "\uE71A";

    [ObservableProperty] private string _ytPingText = "--";
    [ObservableProperty] private Brush _ytPingBrush = ThemeTokens.GetBrush("TextSecondaryBrush");
    [ObservableProperty] private string _dcPingText = "--";
    [ObservableProperty] private Brush _dcPingBrush = ThemeTokens.GetBrush("TextSecondaryBrush");
    [ObservableProperty] private string _lossText = "--%";
    [ObservableProperty] private Brush _lossBrush = ThemeTokens.GetBrush("TextSecondaryBrush");

    [ObservableProperty] private Visibility _overlayVisibility = Visibility.Collapsed;
    [ObservableProperty] private string _winnerPresetName = "";
    [ObservableProperty] private string _winnerStatsText = "";
    [ObservableProperty] private string _applyWinnerButtonText = "";
    [ObservableProperty] private string _flowsealEnvSummary = "YouTube WS: ws-disorder  •  GameFilter: disabled  •  IPSet: none";

    public DashboardViewModel()
    {
        _autoMetricsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _autoMetricsTimer.Tick += (s, e) => _ = MeasureDashboardMetricsAsync();

        _autoApplyCountdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _autoApplyCountdownTimer.Tick += AutoApplyCountdownTimer_Tick;

        StatusTitle = LocalizationService.T("Обход не запущен", "Bypass stopped");
        ActionButtonText = LocalizationService.T("Запустить обход", "Start bypass");
        YtPingText = LocalizationService.T("-- мс", "-- ms");
        DcPingText = LocalizationService.T("-- мс", "-- ms");
        ApplyWinnerButtonText = LocalizationService.T("Готово (15 с)", "Done (15 s)");
    }

    public void OnLoaded()
    {
        ZapretService.OnStatusChanged += OnZapretStatusChanged;
        ZapretService.OnLogReceived += OnZapretLogReceived;
        LocalizationService.LanguageChanged -= OnLanguageChanged;
        LocalizationService.LanguageChanged += OnLanguageChanged;

        LoadPresets();
        RefreshPresetArguments();
        UpdateUIStatus();
        _ = MeasureDashboardMetricsAsync();
        _autoMetricsTimer.Start();

        CheckAndShowDiagnosticRecommendations();
    }

    public void OnUnloaded()
    {
        ZapretService.OnStatusChanged -= OnZapretStatusChanged;
        ZapretService.OnLogReceived -= OnZapretLogReceived;
        LocalizationService.LanguageChanged -= OnLanguageChanged;

        _autoMetricsTimer.Stop();
        _autoApplyCountdownTimer.Stop();
    }

    private void OnLanguageChanged()
    {
        if (_dispatcherQueue != null && !_dispatcherQueue.HasThreadAccess)
        {
            _dispatcherQueue.TryEnqueue(ApplyLanguageRefresh);
        }
        else
        {
            ApplyLanguageRefresh();
        }
    }

    private void ApplyLanguageRefresh()
    {
        UpdateUIStatus();
        RefreshPresetArguments();
        if (Presets.Count == 0)
            PresetArgumentsText = LocalizationService.T("Пресеты (.bat файлы) не найдены в каталоге zapret.", "No preset (.bat) files found in zapret directory.");
        if (_autoApplyCountdownTimer.IsEnabled)
            ApplyWinnerButtonText = LocalizationService.T($"Готово ({_countdownSeconds} с)", $"Done ({_countdownSeconds} s)");
        _ = MeasureDashboardMetricsAsync();
    }

    public void LoadPresets()
    {
        _isLoadingPresets = true;
        try
        {
            Presets = ZapretService.GetPresets();

            if (Presets.Count > 0)
            {
                var savedPreset = SettingsManager.Instance.LastSelectedPreset;
                int savedIndex = Presets.FindIndex(p => p.Equals(savedPreset, StringComparison.OrdinalIgnoreCase));
                if (savedIndex != -1)
                {
                    SelectedPreset = Presets[savedIndex];
                }
                else
                {
                    int generalIndex = Presets.FindIndex(p => p.Equals("general.bat", StringComparison.OrdinalIgnoreCase));
                    SelectedPreset = generalIndex != -1 ? Presets[generalIndex] : Presets[0];
                }
            }
            else
            {
                PresetArgumentsText = LocalizationService.T(
                    "Пресеты (.bat файлы) не найдены в каталоге zapret.",
                    "No preset (.bat) files found in zapret directory.");
            }
        }
        finally
        {
            _isLoadingPresets = false;
        }
    }

    partial void OnSelectedPresetChanged(string value)
    {
        if (string.IsNullOrEmpty(value)) return;

        SettingsManager.Instance.LastSelectedPreset = value;
        SettingsManager.Save();
        RefreshPresetArguments();

        if (!_isLoadingPresets && ZapretService.IsRunning &&
            !string.Equals(value, _runningPreset, StringComparison.OrdinalIgnoreCase))
        {
            PresetRestartBannerVisibility = Visibility.Visible;
        }
        else
        {
            PresetRestartBannerVisibility = Visibility.Collapsed;
        }
    }

    private void RefreshPresetArguments()
    {
        var ytWs = PresetManager.GetYoutubeWsMode();
        var gf = PresetManager.GetGameFilterConfig();
        var ipset = PresetManager.GetIpsetStatus();
        FlowsealEnvSummary = $"YT WS: {ytWs} | Game: {gf.Mode} | IPSet: {ipset}";

        if (string.IsNullOrEmpty(SelectedPreset)) return;
        var rawArgs = ZapretService.ParseArgumentsFromBatch(SelectedPreset, gf.Mode, forService: false);
        PresetArgumentsText = rawArgs.Replace(" --", "\n--").Trim();
    }

    public void UpdateUIStatus()
    {
        bool isRunning = ZapretService.IsRunning;
        string serviceStatus = ZapretService.GetServiceStatus();
        bool diagRunning = ZapretService.IsDiagnosticsRunning;

        IsRunning = isRunning;

        if (isRunning)
        {
            if (string.IsNullOrEmpty(_runningPreset))
                _runningPreset = SelectedPreset;

            StatusBadgeBg = ThemeTokens.GetBrush("StatusSuccessBgBrush");
            StatusBadgeBorder = ThemeTokens.GetBrush("StatusSuccessBorderBrush");
            StatusIconFg = ThemeTokens.GetBrush("StatusSuccessBrush");
            StatusIndicatorIconGlyph = "\uE73E";
            StatusTitle = LocalizationService.T("Обход активен", "Bypass active");
            ServiceNote = LocalizationService.T($"Запущен локально ({SelectedPreset})", $"Running locally ({SelectedPreset})");
            ActionButtonText = LocalizationService.T("Остановить обход", "Stop bypass");

            PresetRestartBannerVisibility = !string.IsNullOrEmpty(_runningPreset) &&
                !string.Equals(SelectedPreset, _runningPreset, StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
        else if (serviceStatus == "RUNNING")
        {
            _runningPreset = "";
            PresetRestartBannerVisibility = Visibility.Collapsed;
            StatusBadgeBg = ThemeTokens.GetBrush("StatusSuccessBgBrush");
            StatusBadgeBorder = ThemeTokens.GetBrush("StatusSuccessBorderBrush");
            StatusIconFg = ThemeTokens.GetBrush("StatusSuccessBrush");
            StatusIndicatorIconGlyph = "\uE73E";
            StatusTitle = LocalizationService.T("Работает служба Windows", "Windows service running");
            ServiceNote = LocalizationService.T("Системный сервис zapret активен", "System service zapret is active");
            ActionButtonText = LocalizationService.T("Перехватить в GUI", "Take over in GUI");
        }
        else if (serviceStatus == "START_PENDING")
        {
            _runningPreset = "";
            PresetRestartBannerVisibility = Visibility.Collapsed;
            StatusBadgeBg = ThemeTokens.GetBrush("StatusWarningBgBrush");
            StatusBadgeBorder = ThemeTokens.GetBrush("StatusWarningBorderBrush");
            StatusIconFg = ThemeTokens.GetBrush("StatusWarningBrush");
            StatusIndicatorIconGlyph = "\uE72C";
            StatusTitle = LocalizationService.T("Запуск службы", "Starting service");
            ServiceNote = LocalizationService.T("Служба Windows инициализируется", "Windows service is starting");
            ActionButtonText = LocalizationService.T("Запустить обход", "Start bypass");
        }
        else
        {
            _runningPreset = "";
            PresetRestartBannerVisibility = Visibility.Collapsed;
            StatusBadgeBg = ThemeTokens.GetBrush("StatusNeutralBgBrush");
            StatusBadgeBorder = ThemeTokens.GetBrush("StatusNeutralBorderBrush");
            StatusIconFg = ThemeTokens.GetBrush("StatusNeutralBrush");
            StatusIndicatorIconGlyph = "\uE71A";
            StatusTitle = LocalizationService.T("Обход остановлен", "Bypass stopped");
            ServiceNote = LocalizationService.T($"Служба Windows: {ZapretService.FormatServiceStatusRu(serviceStatus)}", $"Windows service: {ZapretService.FormatServiceStatusRu(serviceStatus)}");
            ActionButtonText = LocalizationService.T("Запустить обход", "Start bypass");
        }

        IsActionButtonEnabled = !diagRunning;
    }

    private void OnZapretStatusChanged(bool running)
    {
        if (_dispatcherQueue != null && !_dispatcherQueue.HasThreadAccess)
            _dispatcherQueue.TryEnqueue(UpdateUIStatus);
        else
            UpdateUIStatus();
    }

    private void OnZapretLogReceived(string line)
    {
        if (_dispatcherQueue != null && !_dispatcherQueue.HasThreadAccess)
            _dispatcherQueue.TryEnqueue(() => LaunchLogText += line + "\n");
        else
            LaunchLogText += line + "\n";
    }

    [RelayCommand]
    private async Task ApplyChangedPresetAsync()
    {
        if (ZapretService.IsDiagnosticsRunning || string.IsNullOrEmpty(SelectedPreset)) return;

        IsActionButtonEnabled = false;
        IsProgressRingActive = true;
        ProgressRingVisibility = Visibility.Visible;
        try
        {
            string presetToRun = SelectedPreset;
            await Task.Run(() =>
            {
                ZapretService.StopBypass();
                var mode = PresetManager.GetGameFilterConfig().Mode;
                ZapretService.StartBypass(presetToRun, mode);
            });
            _runningPreset = presetToRun;
            PresetRestartBannerVisibility = Visibility.Collapsed;
            UpdateUIStatus();
            _ = MeasureDashboardMetricsAsync();
        }
        finally
        {
            IsActionButtonEnabled = true;
            IsProgressRingActive = false;
            ProgressRingVisibility = Visibility.Collapsed;
        }
    }

    [RelayCommand]
    private async Task ToggleBypassAsync()
    {
        if (ZapretService.IsDiagnosticsRunning) return;

        IsActionButtonEnabled = false;
        IsProgressRingActive = true;
        ProgressRingVisibility = Visibility.Visible;

        try
        {
            await Task.Run(() =>
            {
                if (ZapretService.IsRunning)
                {
                    ZapretService.StopBypass();
                    _runningPreset = "";
                }
                else
                {
                    string presetToRun = SelectedPreset;
                    if (string.IsNullOrEmpty(presetToRun))
                        presetToRun = SettingsManager.Instance.LastSelectedPreset;
                    if (string.IsNullOrEmpty(presetToRun) && Presets.Count > 0)
                        presetToRun = Presets[0];

                    if (string.IsNullOrEmpty(presetToRun)) return;

                    string serviceStatus = ZapretService.GetServiceStatus();
                    if (serviceStatus == "RUNNING")
                        ZapretService.RemoveService();

                    var mode = PresetManager.GetGameFilterConfig().Mode;
                    _runningPreset = presetToRun;
                    ZapretService.StartBypass(presetToRun, mode);
                }
            });

            if (_dispatcherQueue != null && !_dispatcherQueue.HasThreadAccess)
            {
                _dispatcherQueue.TryEnqueue(() =>
                {
                    UpdateUIStatus();
                    _ = MeasureDashboardMetricsAsync();
                });
            }
            else
            {
                UpdateUIStatus();
                _ = MeasureDashboardMetricsAsync();
            }
        }
        finally
        {
            IsActionButtonEnabled = true;
            IsProgressRingActive = false;
            ProgressRingVisibility = Visibility.Collapsed;
        }
    }

    [RelayCommand]
    private void CopyArgs()
    {
        if (!string.IsNullOrEmpty(PresetArgumentsText))
        {
            var dataPackage = new DataPackage();
            dataPackage.SetText(PresetArgumentsText);
            Clipboard.SetContent(dataPackage);
        }
    }

    [RelayCommand]
    private void CopyLog()
    {
        if (!string.IsNullOrEmpty(LaunchLogText))
        {
            var dataPackage = new DataPackage();
            dataPackage.SetText(LaunchLogText);
            Clipboard.SetContent(dataPackage);
        }
    }

    [RelayCommand]
    private void ClearLog()
    {
        LaunchLogText = "";
    }

    [RelayCommand]
    private void ApplyWinnerNow()
    {
        if (DiagnosticResultManager.BestPresets.Count > 0)
            SelectAndApplyPreset(DiagnosticResultManager.BestPresets[0].PresetName);
        CloseRecommendationOverlay();
    }

    [RelayCommand]
    private void CloseOverlay() => CloseRecommendationOverlay();

    public void SelectAndApplyPreset(string presetName)
    {
        int idx = Presets.FindIndex(p => p.Equals(presetName, StringComparison.OrdinalIgnoreCase));
        if (idx != -1)
            SelectedPreset = Presets[idx];

        if (!ZapretService.IsRunning)
            _ = ToggleBypassAsync();
    }

    private async Task MeasureDashboardMetricsAsync()
    {
        if (_isMeasuring) return;
        _isMeasuring = true;

        try
        {
            var ytTask = NetworkLatencyService.MeasureHttpSniLatencyAsync("YouTube", "https://www.youtube.com/generate_204", 1500);
            var dcTask = NetworkLatencyService.MeasureHttpSniLatencyAsync("Discord", "https://discord.com/api/v9/gateway", 1500);
            var lossTask = NetworkLatencyService.MeasurePacketLossAsync("1.1.1.1", 2, 500);

            await Task.WhenAll(ytTask, dcTask, lossTask);

            var resYt = ytTask.Result;
            var resDc = dcTask.Result;
            var lossVal = lossTask.Result;

            YtPingText = resYt.FormattedText;
            YtPingBrush = GetPingColorBrush(resYt);

            DcPingText = resDc.FormattedText;
            DcPingBrush = GetPingColorBrush(resDc);

            LossText = $"{lossVal}%";
            LossBrush = lossVal == 0
                ? ThemeTokens.GetBrush("StatusSuccessBrush")
                : ThemeTokens.GetBrush("StatusDangerBrush");
        }
        finally
        {
            _isMeasuring = false;
        }
    }

    private static Brush GetPingColorBrush(LatencyResult res)
    {
        if (res.IsTlsError || res.IsBlocked || !res.IsSuccess)
            return ThemeTokens.GetBrush("StatusDangerBrush");
        if (res.LatencyMs <= 120)
            return ThemeTokens.GetBrush("StatusSuccessBrush");
        if (res.LatencyMs <= 250)
            return ThemeTokens.GetBrush("StatusWarningBrush");
        return ThemeTokens.GetBrush("TextSecondaryBrush");
    }

    private void AutoApplyCountdownTimer_Tick(object? sender, object e)
    {
        _countdownSeconds--;
        if (_countdownSeconds <= 0)
        {
            _autoApplyCountdownTimer.Stop();
            CloseRecommendationOverlay();
        }
        else
        {
            ApplyWinnerButtonText = LocalizationService.T($"Готово ({_countdownSeconds} с)", $"Done ({_countdownSeconds} s)");
        }
    }

    private void CheckAndShowDiagnosticRecommendations()
    {
        if (!DiagnosticResultManager.HasUnseenResults || DiagnosticResultManager.BestPresets.Count == 0)
            return;

        var winner = DiagnosticResultManager.BestPresets[0];
        WinnerPresetName = winner.PresetName;

        string isp = !IspService.IsUnknownIsp(IspService.CachedIspName)
            ? LocalizationService.T($"  •  Провайдер: {IspService.CachedIspName}", $"  •  ISP: {IspService.CachedIspName}")
            : "";
        WinnerStatsText = $"{winner.SuccessText}{isp}";

        SelectAndApplyPreset(winner.PresetName);

        OverlayVisibility = Visibility.Visible;
        DiagnosticResultManager.MarkAsSeen();

        _countdownSeconds = 15;
        ApplyWinnerButtonText = LocalizationService.T($"Готово ({_countdownSeconds} с)", $"Done ({_countdownSeconds} s)");
        _autoApplyCountdownTimer.Start();
    }

    private void CloseRecommendationOverlay()
    {
        _autoApplyCountdownTimer.Stop();
        OverlayVisibility = Visibility.Collapsed;
    }
}
