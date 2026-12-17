using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using ZapretMirrlyGUI.Services;

namespace ZapretMirrlyGUI.ViewModels;

public partial class TgWsProxyViewModel : ObservableObject
{
    private readonly DispatcherTimer _telemetryTimer;
    private readonly DispatcherTimer _resetConfirmTimer;
    private bool _isPolling = false;
    private bool _resetArmed = false;
    private readonly DispatcherQueue? _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

    private const int MaxUiLogLines = 300;
    private readonly Queue<string> _uiLogLines = new(MaxUiLogLines + 10);

    // ── Status & Telemetry ────────────────────────────────────────────────────

    [ObservableProperty] private bool _isRunning = false;
    [ObservableProperty] private bool _isBusy = false;
    [ObservableProperty] private bool _isNotBusy = true;
    [ObservableProperty] private Visibility _busyRingVisibility = Visibility.Collapsed;

    [ObservableProperty] private string _statusTitle = "Прокси остановлен";
    [ObservableProperty] private string _serviceNote = "Нативное ядро mirrlyengine (MTProto и SOCKS5)";
    [ObservableProperty] private string _actionButtonText = "Запустить прокси";
    [ObservableProperty] private bool _isConnectTelegramEnabled = false;

    [ObservableProperty] private Brush _statusBadgeBg = ThemeTokens.GetBrush("StatusNeutralBgBrush");
    [ObservableProperty] private Brush _statusBadgeBorder = ThemeTokens.GetBrush("StatusNeutralBorderBrush");
    [ObservableProperty] private Brush _statusIconFg = ThemeTokens.GetBrush("StatusNeutralBrush");
    [ObservableProperty] private string _statusIndicatorIconGlyph = "\xE73E";

    [ObservableProperty] private string _proxyPortDisplayText = "127.0.0.1:1443";
    [ObservableProperty] private string _trafficSummaryText = "0 КБ / 0 КБ";
    [ObservableProperty] private string _edgeSummaryText = "--";
    [ObservableProperty] private string _planeNetText = "--";
    [ObservableProperty] private string _planeChatsText = "--";
    [ObservableProperty] private string _planeMediaText = "--";
    [ObservableProperty] private Brush _planeNetBrush = ThemeTokens.GetBrush("TextSecondaryBrush");
    [ObservableProperty] private Brush _planeChatsBrush = ThemeTokens.GetBrush("TextSecondaryBrush");
    [ObservableProperty] private Brush _planeMediaBrush = ThemeTokens.GetBrush("TextSecondaryBrush");

    [ObservableProperty] private string _calibrationStatusText = "Калибровка: ожидание";
    [ObservableProperty] private string _calibrationButtonText = "Калибровать";
    [ObservableProperty] private int _calibrationProgress = 0;
    [ObservableProperty] private bool _isCalibrating = false;
    [ObservableProperty] private Visibility _calibrationProgressVisibility = Visibility.Collapsed;
    [ObservableProperty] private string _emergencyRescueBanner = "";
    [ObservableProperty] private Visibility _emergencyRescueVisibility = Visibility.Collapsed;
    [ObservableProperty] private string _errorBannerText = "";
    [ObservableProperty] private Visibility _errorBannerVisibility = Visibility.Collapsed;
    [ObservableProperty] private string _effectiveReadbackText = "Активно в ядре: ожидание запуска";
    [ObservableProperty] private string _advancedSummaryText = "chrome • sni_mid";
    [ObservableProperty] private string _resetCacheButtonText = "Сброс кэша";

    [ObservableProperty] private string _launchLogText = "";

    // ── Editable Configuration ────────────────────────────────────────────────

    private static readonly string[] ProxyModes = { "MTPROTO", "SOCKS5" };
    private static readonly string[] DohModes = { "auto", "system_only", "yandex", "adguard", "cloudflare_clean", "comss" };
    private static readonly string[] SpeedPresets = { "ECO", "BALANCED", "TURBO", "ULTRA" };
    private static readonly string[] TlsFingerprints = { "chrome", "firefox", "safari", "ios", "randomized" };
    private static readonly string[] SplitModes = { "sni_mid", "byte_2", "byte_5", "multisplit" };

    [ObservableProperty] private bool _autoStartWithApp = true;
    [ObservableProperty] private int _proxyModeIndex = 0;
    [ObservableProperty] private Visibility _mtprotoConfigVisibility = Visibility.Visible;
    [ObservableProperty] private Visibility _socks5ConfigVisibility = Visibility.Collapsed;
    [ObservableProperty] private string _listenHostText = "127.0.0.1";
    [ObservableProperty] private string _proxyPortText = "1443";
    [ObservableProperty] private string _proxySecretText = "";
    [ObservableProperty] private int _autoPilotModeIndex = 1;
    [ObservableProperty] private bool _isManualDpiControlsEnabled = false;

    [ObservableProperty] private int _dohModeIndex = 0;
    [ObservableProperty] private int _speedPresetIndex = 2;
    [ObservableProperty] private bool _cfProxyEnabled = true;
    [ObservableProperty] private string _cfWorkerDomainText = "";

    [ObservableProperty] private int _socks5UplinkIndex = 1;
    [ObservableProperty] private bool _socks5Optimistic = true;
    [ObservableProperty] private string _socks5Username = "";
    [ObservableProperty] private string _socks5Password = "";

    [ObservableProperty] private bool _tlsEnabled = false;
    [ObservableProperty] private int _tlsFingerprintIndex = 0;
    [ObservableProperty] private int _tlsSplitModeIndex = 0;
    [ObservableProperty] private bool _tlsClientHelloSplit = true;
    [ObservableProperty] private bool _tlsSplitAllDomains = true;
    [ObservableProperty] private bool _tlsRecordPadding = true;
    [ObservableProperty] private bool _wsHttpFallback = true;
    [ObservableProperty] private bool _mediaCdnStripe = true;
    [ObservableProperty] private bool _flowsealPerDc = true;
    [ObservableProperty] private bool _socks5SafeMediaHandshake = true;
    [ObservableProperty] private bool _tcpNoDelay = true;

    public TgWsProxyViewModel()
    {
        _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _telemetryTimer.Tick += (s, e) => _ = RefreshTelemetryAsync();

        _resetConfirmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _resetConfirmTimer.Tick += (s, e) =>
        {
            _resetConfirmTimer.Stop();
            _resetArmed = false;
            ResetCacheButtonText = LocalizationService.T("Сброс кэша", "Reset cache");
        };

        StatusTitle = LocalizationService.T("Прокси остановлен", "Proxy stopped");
        ServiceNote = LocalizationService.T("Нативное ядро mirrlyengine (MTProto и SOCKS5)", "Native mirrlyengine core (MTProto & SOCKS5)");
        ActionButtonText = LocalizationService.T("Запустить прокси", "Start proxy");
        CalibrationStatusText = LocalizationService.T("Калибровка: ожидание", "Calibration: idle");
        CalibrationButtonText = LocalizationService.T("Калибровать", "Calibrate");
        EffectiveReadbackText = LocalizationService.T("Активно в ядре: ожидание запуска", "Active in core: waiting for start");
        ResetCacheButtonText = LocalizationService.T("Сброс кэша", "Reset cache");
        TrafficSummaryText = LocalizationService.T("0 КБ / 0 КБ", "0 KB / 0 KB");

        LoadFromSettings();

        foreach (var log in TgWsProxyService.GetLogHistory())
        {
            _uiLogLines.Enqueue(log);
            while (_uiLogLines.Count > MaxUiLogLines) _uiLogLines.Dequeue();
        }
        RebuildLogText();
    }

    partial void OnIsBusyChanged(bool value)
    {
        IsNotBusy = !value;
        BusyRingVisibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    partial void OnIsCalibratingChanged(bool value)
    {
        CalibrationButtonText = value
            ? LocalizationService.T("Отмена", "Cancel")
            : LocalizationService.T("Калибровать", "Calibrate");
    }

    partial void OnTlsFingerprintIndexChanged(int value) => UpdateAdvancedSummary();
    partial void OnTlsSplitModeIndexChanged(int value) => UpdateAdvancedSummary();

    private void UpdateAdvancedSummary()
    {
        string fp = TlsFingerprints[Math.Clamp(TlsFingerprintIndex, 0, TlsFingerprints.Length - 1)];
        string sp = SplitModes[Math.Clamp(TlsSplitModeIndex, 0, SplitModes.Length - 1)];
        AdvancedSummaryText = $"{fp} • {sp}";
    }

    public void LoadFromSettings()
    {
        var s = SettingsManager.Instance;
        AutoStartWithApp = s.TgWsProxyAutoStart;
        ProxyModeIndex = string.Equals(s.ProxyMode, "SOCKS5", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        ListenHostText = string.IsNullOrWhiteSpace(s.TgWsProxyHost) ? "127.0.0.1" : s.TgWsProxyHost;
        ProxyPortText = (ProxyModeIndex == 1 ? s.Socks5ProxyPort : s.TgWsProxyPort).ToString();
        ProxySecretText = s.TgWsProxySecret;
        AutoPilotModeIndex = Math.Clamp(s.AutoPilotMode, 0, 2);
        UpdateModeVisibilities();

        int dohIdx = Array.FindIndex(DohModes, d => d.Equals(s.ProxyDohMode, StringComparison.OrdinalIgnoreCase));
        DohModeIndex = dohIdx >= 0 ? dohIdx : 0;

        int spdIdx = Array.FindIndex(SpeedPresets, p => p.Equals(s.ProxySpeedPreset, StringComparison.OrdinalIgnoreCase));
        SpeedPresetIndex = spdIdx >= 0 ? spdIdx : 2;

        CfProxyEnabled = s.TgWsProxyCfProxy;
        CfWorkerDomainText = s.TgWsProxyWorkerDomains;

        Socks5UplinkIndex = s.ProxySocks5UplinkMode == 0 ? 0 : 1;
        Socks5Optimistic = s.ProxySocks5Optimistic;
        Socks5Username = s.ProxySocks5Username;
        Socks5Password = s.ProxySocks5Password;

        TlsEnabled = s.ProxyTlsEnabled;
        int fpIdx = Array.FindIndex(TlsFingerprints, f => f.Equals(s.ProxyTlsFingerprint, StringComparison.OrdinalIgnoreCase));
        TlsFingerprintIndex = fpIdx >= 0 ? fpIdx : 0;

        int spIdx = Array.FindIndex(SplitModes, m => m.Equals(s.ProxyTlsSplitMode, StringComparison.OrdinalIgnoreCase));
        TlsSplitModeIndex = spIdx >= 0 ? spIdx : 0;

        TlsClientHelloSplit = s.ProxyTlsClientHelloSplit;
        TlsSplitAllDomains = s.ProxyTlsSplitAllDomains;
        TlsRecordPadding = s.ProxyTlsRecordPadding;
        WsHttpFallback = s.ProxyWsHttpFallback;
        MediaCdnStripe = s.ProxyMediaCdnStripe;
        FlowsealPerDc = s.ProxyFlowsealPerDc;
        Socks5SafeMediaHandshake = s.ProxySocks5SafeMediaHandshake;
        TcpNoDelay = s.ProxyTcpNoDelay;
        UpdateAdvancedSummary();
    }

    partial void OnProxyModeIndexChanged(int value)
    {
        var s = SettingsManager.Instance;
        ProxyPortText = (value == 1 ? s.Socks5ProxyPort : s.TgWsProxyPort).ToString();
        UpdateModeVisibilities();
    }

    partial void OnAutoPilotModeIndexChanged(int value) => UpdateModeVisibilities();

    private void UpdateModeVisibilities()
    {
        bool isSocks = ProxyModeIndex == 1;
        MtprotoConfigVisibility = isSocks ? Visibility.Collapsed : Visibility.Visible;
        Socks5ConfigVisibility = isSocks ? Visibility.Visible : Visibility.Collapsed;
        IsManualDpiControlsEnabled = AutoPilotModeIndex != 1;
    }

    public void OnNavigatedTo()
    {
        LoadFromSettings();
        TgWsProxyService.OnStatusChanged += OnStatusChangedHandler;
        TgWsProxyService.OnLogReceived += OnLogReceivedHandler;
        LocalizationService.LanguageChanged -= OnLanguageChanged;
        LocalizationService.LanguageChanged += OnLanguageChanged;

        ApplyLocalizedStaticLabels();
        UpdateStatusUI(TgWsProxyService.IsRunning);
        _ = RefreshTelemetryAsync();
        _telemetryTimer.Start();
    }

    public void OnNavigatedFrom()
    {
        TgWsProxyService.OnStatusChanged -= OnStatusChangedHandler;
        TgWsProxyService.OnLogReceived -= OnLogReceivedHandler;
        LocalizationService.LanguageChanged -= OnLanguageChanged;

        _telemetryTimer.Stop();
        _resetConfirmTimer.Stop();
        _resetArmed = false;
        ResetCacheButtonText = LocalizationService.T("Сброс кэша", "Reset cache");
    }

    private void OnLanguageChanged()
    {
        if (_dispatcherQueue != null && !_dispatcherQueue.HasThreadAccess)
            _dispatcherQueue.TryEnqueue(() =>
            {
                ApplyLocalizedStaticLabels();
                UpdateStatusUI(TgWsProxyService.IsRunning);
                _ = RefreshTelemetryAsync();
            });
        else
        {
            ApplyLocalizedStaticLabels();
            UpdateStatusUI(TgWsProxyService.IsRunning);
            _ = RefreshTelemetryAsync();
        }
    }

    private void ApplyLocalizedStaticLabels()
    {
        CalibrationButtonText = IsCalibrating
            ? LocalizationService.T("Отмена", "Cancel")
            : LocalizationService.T("Калибровать", "Calibrate");
        ResetCacheButtonText = _resetArmed
            ? LocalizationService.T("Точно?", "Sure?")
            : LocalizationService.T("Сброс кэша", "Reset cache");
        if (!TgWsProxyService.IsRunning)
            EffectiveReadbackText = LocalizationService.T("Активно в ядре: ожидание запуска", "Active in core: waiting for start");
    }

    private void OnStatusChangedHandler(bool isRunning)
    {
        if (_dispatcherQueue != null && !_dispatcherQueue.HasThreadAccess)
            _dispatcherQueue.TryEnqueue(() => UpdateStatusUI(isRunning));
        else
            UpdateStatusUI(isRunning);
    }

    private void OnLogReceivedHandler(string logLine)
    {
        if (_dispatcherQueue != null && !_dispatcherQueue.HasThreadAccess)
            _dispatcherQueue.TryEnqueue(() => AppendLogLine(logLine));
        else
            AppendLogLine(logLine);
    }

    private void AppendLogLine(string logLine)
    {
        _uiLogLines.Enqueue(logLine);
        while (_uiLogLines.Count > MaxUiLogLines) _uiLogLines.Dequeue();
        RebuildLogText();
    }

    private void RebuildLogText()
    {
        var sb = new StringBuilder(_uiLogLines.Count * 80);
        foreach (var line in _uiLogLines) sb.AppendLine(line);
        LaunchLogText = sb.ToString();
    }

    public void UpdateStatusUI(bool isRunning)
    {
        IsRunning = isRunning;

        if (isRunning)
        {
            StatusBadgeBg = ThemeTokens.GetBrush("StatusSuccessBgBrush");
            StatusBadgeBorder = ThemeTokens.GetBrush("StatusSuccessBorderBrush");
            StatusIconFg = ThemeTokens.GetBrush("StatusSuccessBrush");
            StatusIndicatorIconGlyph = "\xE73E";
            StatusTitle = LocalizationService.T($"Прокси активен ({TgWsProxyService.ActiveMode})", $"Proxy active ({TgWsProxyService.ActiveMode})");
            ServiceNote = $"{TgWsProxyService.ActiveHost}:{TgWsProxyService.ActivePort} • mirrlyengine";
            ActionButtonText = LocalizationService.T("Остановить прокси", "Stop proxy");
            IsConnectTelegramEnabled = true;
            ErrorBannerVisibility = Visibility.Collapsed;
        }
        else
        {
            string? err = TgWsProxyService.LastError;
            if (!string.IsNullOrWhiteSpace(err))
            {
                ErrorBannerText = err;
                ErrorBannerVisibility = Visibility.Visible;
                StatusBadgeBg = ThemeTokens.GetBrush("StatusDangerBgBrush");
                StatusBadgeBorder = ThemeTokens.GetBrush("StatusDangerBorderBrush");
                StatusIconFg = ThemeTokens.GetBrush("StatusDangerBrush");
                StatusIndicatorIconGlyph = "\xE7BA";
            }
            else
            {
                ErrorBannerVisibility = Visibility.Collapsed;
                StatusBadgeBg = ThemeTokens.GetBrush("StatusNeutralBgBrush");
                StatusBadgeBorder = ThemeTokens.GetBrush("StatusNeutralBorderBrush");
                StatusIconFg = ThemeTokens.GetBrush("StatusNeutralBrush");
                StatusIndicatorIconGlyph = "\xE73E";
            }

            StatusTitle = LocalizationService.T("Прокси остановлен", "Proxy stopped");
            ServiceNote = LocalizationService.T("Нативное ядро mirrlyengine (MTProto и SOCKS5)", "Native mirrlyengine core (MTProto & SOCKS5)");
            ActionButtonText = LocalizationService.T("Запустить прокси", "Start proxy");
            IsConnectTelegramEnabled = false;
        }
    }

    [RelayCommand]
    private async Task ToggleProxyAsync()
    {
        if (IsBusy) return;
        IsBusy = true;

        try
        {
            if (TgWsProxyService.IsRunning)
            {
                await TgWsProxyService.StopProxyAsync();
            }
            else if (SaveSettingsToStore())
            {
                await TgWsProxyService.StartProxyAsync();
            }
            await RefreshTelemetryAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ConnectTelegram()
    {
        if (TgWsProxyService.OpenConnectTelegramLink(out var msg))
        {
            AppendLogLine($"[GUI] {msg}");
        }
        else
        {
            CopyProxyLink();
            AppendLogLine(LocalizationService.T(
                $"[GUI ERROR] {msg} Ссылка скопирована в буфер обмена.",
                $"[GUI ERROR] {msg} Link copied to clipboard."));
        }
    }

    [RelayCommand]
    private void CopyProxyLink()
    {
        try
        {
            string link = TgWsProxyService.GetConnectTelegramUrl();
            var package = new DataPackage();
            package.SetText(link);
            Clipboard.SetContent(package);
        }
        catch { }
    }

    [RelayCommand]
    private void RegenerateSecret()
    {
        var randomBytes = new byte[16];
        RandomNumberGenerator.Fill(randomBytes);
        ProxySecretText = Convert.ToHexString(randomBytes).ToLowerInvariant();
    }

    [RelayCommand]
    private async Task StartCalibrationAsync()
    {
        if (IsCalibrating)
        {
            TgWsProxyService.CancelCalibration();
            await RefreshTelemetryAsync();
            return;
        }
        if (AutoPilotModeIndex == 0)
        {
            AppendLogLine("[AUTOPILOT WARN] Switch Auto-Pilot from Manual to Full Auto or Emergency Rescue before calibrating.");
            ErrorBannerText = LocalizationService.T(
                "Для калибровки переключите Auto-Pilot из режима Manual.",
                "Switch Auto-Pilot from Manual to run calibration.");
            ErrorBannerVisibility = Visibility.Visible;
            return;
        }
        if (!SaveSettingsToStore()) return;
        await TgWsProxyService.StartCalibrationAsync(forceRecalibrate: true);
        await RefreshTelemetryAsync();
    }

    public bool ArmOrResetCalibrationCache()
    {
        if (!_resetArmed)
        {
            _resetArmed = true;
            ResetCacheButtonText = LocalizationService.T("Точно?", "Sure?");
            _resetConfirmTimer.Start();
            return false;
        }

        _resetConfirmTimer.Stop();
        _resetArmed = false;
        ResetCacheButtonText = LocalizationService.T("Сброс кэша", "Reset cache");
        TgWsProxyService.ResetCalibrationCache();
        CalibrationStatusText = LocalizationService.T("Кэш калибровки сброшен", "Calibration cache cleared");
        return true;
    }

    [RelayCommand]
    private async Task ProbeHealthAsync()
    {
        await TgWsProxyService.ProbeHealthAsync();
        await RefreshTelemetryAsync();
    }

    [RelayCommand]
    private void CopyLog()
    {
        if (string.IsNullOrEmpty(LaunchLogText)) return;
        var package = new DataPackage();
        package.SetText(LaunchLogText);
        Clipboard.SetContent(package);
    }

    [RelayCommand]
    private void ClearLog()
    {
        _uiLogLines.Clear();
        LaunchLogText = string.Empty;
    }

    partial void OnAutoStartWithAppChanged(bool value)
    {
        SettingsManager.Instance.TgWsProxyAutoStart = value;
        SettingsManager.Save();
    }

    private bool SaveSettingsToStore()
    {
        if (!int.TryParse(ProxyPortText, out var port) || port <= 0 || port > 65535)
        {
            ErrorBannerText = LocalizationService.T(
                "Укажите корректный порт от 1 до 65535.",
                "Enter a valid port between 1 and 65535.");
            ErrorBannerVisibility = Visibility.Visible;
            return false;
        }

        string host = string.IsNullOrWhiteSpace(ListenHostText) ? "127.0.0.1" : ListenHostText.Trim();
        ErrorBannerVisibility = Visibility.Collapsed;

        var s = SettingsManager.Instance;
        s.TgWsProxyAutoStart = AutoStartWithApp;
        s.TgWsProxyHost = host;
        s.ProxyMode = ProxyModes[Math.Clamp(ProxyModeIndex, 0, ProxyModes.Length - 1)];
        if (s.ProxyMode == "SOCKS5")
            s.Socks5ProxyPort = port;
        else
            s.TgWsProxyPort = port;

        s.TgWsProxySecret = TgWsProxyService.NormalizeSecret(ProxySecretText);
        s.AutoPilotMode = Math.Clamp(AutoPilotModeIndex, 0, 2);

        s.ProxyDohMode = DohModes[Math.Clamp(DohModeIndex, 0, DohModes.Length - 1)];
        s.ProxySpeedPreset = SpeedPresets[Math.Clamp(SpeedPresetIndex, 0, SpeedPresets.Length - 1)];
        s.TgWsProxyCfProxy = CfProxyEnabled;
        s.TgWsProxyWorkerDomains = CfWorkerDomainText.Trim();

        s.ProxySocks5UplinkMode = Socks5UplinkIndex == 0 ? 0 : 1;
        s.ProxySocks5Optimistic = Socks5Optimistic;
        s.ProxySocks5Username = Socks5Username.Trim();
        s.ProxySocks5Password = Socks5Password;

        s.ProxyTlsEnabled = TlsEnabled;
        s.ProxyTlsFingerprint = TlsFingerprints[Math.Clamp(TlsFingerprintIndex, 0, TlsFingerprints.Length - 1)];
        s.ProxyTlsSplitMode = SplitModes[Math.Clamp(TlsSplitModeIndex, 0, SplitModes.Length - 1)];
        s.ProxyTlsClientHelloSplit = TlsClientHelloSplit;
        s.ProxyTlsSplitAllDomains = TlsSplitAllDomains;
        s.ProxyTlsRecordPadding = TlsRecordPadding;
        s.ProxyWsHttpFallback = WsHttpFallback;
        s.ProxyMediaCdnStripe = MediaCdnStripe;
        s.ProxyFlowsealPerDc = FlowsealPerDc;
        s.ProxySocks5SafeMediaHandshake = Socks5SafeMediaHandshake;
        s.ProxyTcpNoDelay = TcpNoDelay;

        SettingsManager.Save();
        return true;
    }

    public async Task<bool> SaveAndApplyAsync()
    {
        if (!SaveSettingsToStore()) return false;
        if (IsBusy) return false;

        IsBusy = true;
        try
        {
            await TgWsProxyService.ApplySettingsAndRestartIfNeededAsync();
            UpdateStatusUI(TgWsProxyService.IsRunning);
            await RefreshTelemetryAsync();
            return string.IsNullOrEmpty(TgWsProxyService.LastError);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshTelemetryAsync()
    {
        if (_isPolling) return;
        _isPolling = true;

        try
        {
            var stats = await Task.Run(() => TgWsProxyService.GetStatsSnapshot());

            int displayPort = stats.Running
                ? stats.ActivePort
                : (ProxyModeIndex == 1
                    ? SettingsManager.Instance.Socks5ProxyPort
                    : SettingsManager.Instance.TgWsProxyPort);
            string displayHost = stats.Running
                ? stats.Host
                : (string.IsNullOrWhiteSpace(ListenHostText) ? "127.0.0.1" : ListenHostText.Trim());
            ProxyPortDisplayText = $"{displayHost}:{displayPort}";

            TrafficSummaryText = $"{FormatBytes(stats.TxBytes)} / {FormatBytes(stats.RxBytes)}  ({stats.ActiveConns} {LocalizationService.T("акт.", "act.")})";

            string edgeName = string.IsNullOrWhiteSpace(stats.ActiveEdgeDomain) ? "--" : stats.ActiveEdgeDomain;
            string rtt = stats.MinRttMs is >= 0 ? $" ({stats.MinRttMs} {LocalizationService.T("мс", "ms")})" : "";
            EdgeSummaryText = $"{edgeName}{rtt} [{stats.HealthyDomains}/{stats.TotalDomains}]";

            var green = ThemeTokens.GetBrush("StatusSuccessBrush");
            var amber = ThemeTokens.GetBrush("StatusWarningBrush");
            var red = ThemeTokens.GetBrush("StatusDangerBrush");
            var neutral = ThemeTokens.GetBrush("TextSecondaryBrush");

            bool calibratingNow = string.Equals(stats.CalibrationState, "running", StringComparison.OrdinalIgnoreCase);

            if (stats.Running)
            {
                PlaneNetText = stats.PlaneNetworkOnline ? LocalizationService.T("Онлайн", "Online") : LocalizationService.T("Офлайн", "Offline");
                PlaneNetBrush = stats.PlaneNetworkOnline ? green : red;
                PlaneChatsText = stats.PlaneChatsOk ? LocalizationService.T("ОК", "OK") : (calibratingNow ? LocalizationService.T("Калибр.", "Calibr.") : LocalizationService.T("Сбой", "Fail"));
                PlaneChatsBrush = stats.PlaneChatsOk ? green : (calibratingNow ? amber : red);
                PlaneMediaText = stats.PlaneMediaOk ? LocalizationService.T("ОК", "OK") : (calibratingNow ? LocalizationService.T("Калибр.", "Calibr.") : LocalizationService.T("Сбой", "Fail"));
                PlaneMediaBrush = stats.PlaneMediaOk ? green : (calibratingNow ? amber : red);
            }
            else
            {
                PlaneNetText = "--"; PlaneNetBrush = neutral;
                PlaneChatsText = "--"; PlaneChatsBrush = neutral;
                PlaneMediaText = "--"; PlaneMediaBrush = neutral;
            }

            IsCalibrating = string.Equals(stats.CalibrationState, "running", StringComparison.OrdinalIgnoreCase);
            CalibrationProgress = stats.CalibrationProgress;
            CalibrationProgressVisibility = IsCalibrating ? Visibility.Visible : Visibility.Collapsed;
            CalibrationStatusText = stats.CalibrationState switch
            {
                "running" => LocalizationService.T($"Калибровка: {stats.CalibrationPhase} ({stats.CalibrationProgress}%)", $"Calibrating: {stats.CalibrationPhase} ({stats.CalibrationProgress}%)"),
                "completed" => LocalizationService.T("Калибровка завершена (профиль применён)", "Calibration complete (profile applied)"),
                "canceled" => LocalizationService.T("Калибровка отменена", "Calibration canceled"),
                "error" => LocalizationService.T("Калибровка завершилась с ошибкой", "Calibration failed"),
                _ => stats.AutoPilotMode == 1 ? LocalizationService.T("Auto-Pilot Full Auto готов", "Auto-Pilot Full Auto ready") :
                     stats.AutoPilotMode == 2 ? LocalizationService.T("Emergency Rescue активен", "Emergency Rescue active") :
                     LocalizationService.T("Ручной режим (Auto-Pilot выкл)", "Manual mode (Auto-Pilot off)")
            };

            if (stats.EmergencyRescueApplied)
            {
                EmergencyRescueBanner = LocalizationService.T($"Emergency Rescue применён: {stats.EmergencyRescueReason}", $"Emergency Rescue applied: {stats.EmergencyRescueReason}");
                EmergencyRescueVisibility = Visibility.Visible;
            }
            else
            {
                EmergencyRescueVisibility = Visibility.Collapsed;
            }

            EffectiveReadbackText = LocalizationService.T(
                $"Активно в ядре: DoH={stats.EffectiveDohMode}, TLS={stats.EffectiveTlsProfile}, AutoPilot={stats.AutoPilotMode}",
                $"Active in core: DoH={stats.EffectiveDohMode}, TLS={stats.EffectiveTlsProfile}, AutoPilot={stats.AutoPilotMode}");
        }
        finally
        {
            _isPolling = false;
        }
    }

    private static string FormatBytes(ulong bytes)
    {
        if (bytes < 1024) return $"{bytes} {LocalizationService.T("Б", "B")}";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} {LocalizationService.T("КБ", "KB")}";
        if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} {LocalizationService.T("МБ", "MB")}";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} {LocalizationService.T("ГБ", "GB")}";
    }
}
