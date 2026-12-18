using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using ZapretMirrlyGUI.Services;

namespace ZapretMirrlyGUI;

public sealed partial class TrayWindow : Window
{
    private readonly MainWindow _mainWindow;
    private readonly DispatcherTimer _autoPingTimer;
    private bool _isPingMeasuring = false;
    private bool _isBusy = false;
    private bool _isFlyoutOpen = false;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS
    {
        public int left;
        public int right;
        public int top;
        public int bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    public TrayWindow(MainWindow mainWindow)
    {
        InitializeComponent();
        _mainWindow = mainWindow;
        ExtendsContentIntoTitleBar = true;

        _autoPingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _autoPingTimer.Tick += (s, e) => _ = UpdateTrayMetricsAsync();

        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
        var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);

        MARGINS margins = new MARGINS { left = -1, right = -1, top = -1, bottom = -1 };
        DwmExtendFrameIntoClientArea(hWnd, ref margins);

        appWindow.TitleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        appWindow.TitleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;

        if (appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter overlapped)
        {
            overlapped.IsResizable = false;
            overlapped.IsAlwaysOnTop = true;
            overlapped.SetBorderAndTitleBar(true, false);
        }

        int cornerPreference = 3; // DWMWCP_ROUND
        DwmSetWindowAttribute(hWnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPreference, sizeof(int));

        int transitionsDisabled = 1;
        DwmSetWindowAttribute(hWnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref transitionsDisabled, sizeof(int));

        ApplyThemeSettings();
        ApplyLanguage();

        TrayVersionText.Text = $"v{AppUpdateService.CurrentGuiVersion}";
        MenuVersionText.Text = $"Zapret Mirrly GUI v{AppUpdateService.CurrentGuiVersion}";

        UpdateUiState();
        ZapretService.OnStatusChanged += ZapretService_OnStatusChanged;
        TgWsProxyService.OnStatusChanged += TgWsProxyService_OnStatusChanged;

        this.Activated += TrayWindow_Activated;
        this.Closed += TrayWindow_Closed;
    }

    private void ZapretService_OnStatusChanged(bool isRunning)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            UpdateUiState();
            _ = UpdateTrayMetricsAsync();
        });
    }

    private void TgWsProxyService_OnStatusChanged(bool isRunning)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            UpdateUiState();
            _ = UpdateTrayMetricsAsync();
        });
    }

    private void TrayWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            if (_isFlyoutOpen) return;
            AppWindow.Hide();
            _autoPingTimer.Stop();
        }
        else
        {
            _autoPingTimer.Start();
            _ = UpdateTrayMetricsAsync();
        }
    }

    private void TrayWindow_Closed(object sender, WindowEventArgs args)
    {
        _autoPingTimer.Stop();
        ZapretService.OnStatusChanged -= ZapretService_OnStatusChanged;
        TgWsProxyService.OnStatusChanged -= TgWsProxyService_OnStatusChanged;
    }

    public void ShowAndPosition(bool isMenuMode)
    {
        if (isMenuMode)
        {
            VpnPanel.Visibility = Visibility.Collapsed;
            MenuPanel.Visibility = Visibility.Visible;

            bool tgRunning = TgWsProxyService.IsRunning;
            MenuConnectTelegramButton.IsEnabled = tgRunning;
            MenuConnectTelegramButton.Opacity = tgRunning ? 1.0 : 0.48;
        }
        else
        {
            VpnPanel.Visibility = Visibility.Visible;
            MenuPanel.Visibility = Visibility.Collapsed;
        }

        UpdateUiState();
        UpdateTrayUpdateStatus();

        double dipWidth = isMenuMode ? 228.0 : 276.0;
        FrameworkElement activePanel = isMenuMode ? MenuPanel : VpnPanel;
        activePanel.Measure(new Windows.Foundation.Size(dipWidth, 900));
        double dipHeight = Math.Max(140.0, activePanel.DesiredSize.Height + 4.0);

        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        uint dpi = GetDpiForWindow(hWnd);
        double scale = dpi > 0 ? dpi / 96.0 : 1.0;

        int physicalWidth = (int)Math.Round(dipWidth * scale);
        int physicalHeight = (int)Math.Round(dipHeight * scale);

        var displayArea = Microsoft.UI.Windowing.DisplayArea.Primary;
        int workX = displayArea.WorkArea.X;
        int workY = displayArea.WorkArea.Y;
        int workW = displayArea.WorkArea.Width;
        int workH = displayArea.WorkArea.Height;

        int posX, posY;
        if (isMenuMode)
        {
            GetCursorPos(out var pt);
            posX = pt.x;
            posY = pt.y;

            if (posX + physicalWidth > workX + workW)
                posX = workX + workW - physicalWidth - (int)Math.Round(8 * scale);
            if (posY + physicalHeight > workY + workH)
                posY = workY + workH - physicalHeight - (int)Math.Round(8 * scale);
            posX = Math.Max(workX + 4, posX);
            posY = Math.Max(workY + 4, posY);
        }
        else
        {
            posX = workX + workW - physicalWidth - (int)Math.Round(10 * scale);
            posY = workY + workH - physicalHeight - (int)Math.Round(10 * scale);
        }

        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(posX, posY, physicalWidth, physicalHeight));
        AppWindow.Show();
        SetForegroundWindow(hWnd);

        if (AccessibilityService.AreAnimationsEnabled())
        {
            AnimationHelper.AnimateElementEntrance(activePanel, 0, 8, scaleFrom: 0.985, durationMs: 160);
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            Control? initialFocus = isMenuMode
                ? MenuOpenAppButton
                : (UpdateBadgeButton.Visibility == Visibility.Visible ? UpdateBadgeButton : PowerButton);
            initialFocus?.Focus(FocusState.Programmatic);
        });
    }

    private void TrayContentRoot_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && !_isFlyoutOpen)
        {
            e.Handled = true;
            AppWindow.Hide();
            _autoPingTimer.Stop();
        }
    }

    private void UpdateUiState()
    {
        bool isZapretRunning = ZapretService.IsRunning;
        bool isTgRunning = TgWsProxyService.IsRunning;

        var successBrush = ThemeTokens.GetBrush("StatusSuccessBrush");
        var successBg = ThemeTokens.GetBrush("StatusSuccessBgBrush");
        var successBorder = ThemeTokens.GetBrush("StatusSuccessBorderBrush");
        var neutralCardBg = ThemeTokens.GetBrush("CardBackgroundBrush");
        var neutralBorder = ThemeTokens.GetBrush("CardBorderBrush");
        var textSecondary = ThemeTokens.GetBrush("TextSecondaryBrush");

        if (TrayHeaderDot != null)
            TrayHeaderDot.Fill = (isZapretRunning || isTgRunning) ? successBrush : ThemeTokens.GetBrush("StatusNeutralBrush");

        if (isZapretRunning)
        {
            PowerButton.Background = successBg;
            PowerButton.BorderBrush = successBorder;
            PowerIcon.Fill = successBrush;
            TrayDpiStateText.Text = LocalizationService.T("Активен (winws2)", "Active (winws2)");
            TrayDpiStateText.Foreground = successBrush;
        }
        else
        {
            PowerButton.Background = neutralCardBg;
            PowerButton.BorderBrush = neutralBorder;
            PowerIcon.Fill = textSecondary;
            TrayDpiStateText.Text = LocalizationService.T("Остановлен", "Stopped");
            TrayDpiStateText.Foreground = textSecondary;
        }

        string proto = string.Equals(SettingsManager.Instance.ProxyMode, "SOCKS5", StringComparison.OrdinalIgnoreCase)
            ? "SOCKS5"
            : "MTProto";

        if (isTgRunning)
        {
            TgPowerButton.Background = successBg;
            TgPowerButton.BorderBrush = successBorder;
            TgPowerIcon.Fill = successBrush;
            TrayTgStateText.Text = $"{TgWsProxyService.ActiveMode} • :{TgWsProxyService.ActivePort}";
            TrayTgStateText.Foreground = successBrush;
        }
        else
        {
            TgPowerButton.Background = neutralCardBg;
            TgPowerButton.BorderBrush = neutralBorder;
            TgPowerIcon.Fill = textSecondary;
            TrayTgStateText.Text = $"{proto} • {LocalizationService.T("Выкл", "Off")}";
            TrayTgStateText.Foreground = textSecondary;
        }

        if (TrayDpiPingText != null && (TrayDpiPingText.Text == "-- мс" || TrayDpiPingText.Text == "-- ms"))
            TrayDpiPingText.Text = LocalizationService.T("-- мс", "-- ms");
        if (TrayTgPingText != null && (TrayTgPingText.Text == "-- мс" || TrayTgPingText.Text == "-- ms"))
            TrayTgPingText.Text = LocalizationService.T("-- мс", "-- ms");

        WidgetConnectTelegramButton.IsEnabled = isTgRunning;
        WidgetConnectTelegramButton.Opacity = isTgRunning ? 1.0 : 0.45;

        bool anyRunning = isZapretRunning || isTgRunning;
        if (anyRunning)
        {
            ToggleAllTextBlock.Text = LocalizationService.T("Остановить всё", "Stop all");
            MenuToggleAllIcon.Glyph = "\uE10A";
            MenuToggleAllIcon.Foreground = ThemeTokens.GetBrush("StatusDangerBrush");
            MenuToggleAllText.Text = LocalizationService.T("Остановить всё", "Stop all");
        }
        else
        {
            ToggleAllTextBlock.Text = LocalizationService.T("Запустить всё", "Start all");
            MenuToggleAllIcon.Glyph = "\uE7E8";
            MenuToggleAllIcon.Foreground = successBrush;
            MenuToggleAllText.Text = LocalizationService.T("Запустить всё", "Start all");
        }

        var activePreset = SettingsManager.Instance.LastSelectedPreset;
        ActivePresetNameText.Text = string.IsNullOrEmpty(activePreset) ? "general.bat" : activePreset;

        AutomationProperties.SetName(PowerButton, $"{LocalizationService.T("DPI обход", "DPI Bypass")}: {TrayDpiStateText.Text}");
        AutomationProperties.SetName(TgPowerButton, $"Telegram: {TrayTgStateText.Text}");
        AutomationProperties.SetName(PresetPickerButton, $"{LocalizationService.T("Активный пресет", "Active preset")}: {ActivePresetNameText.Text}");
        AutomationProperties.SetName(ToggleAllButton, ToggleAllTextBlock.Text);
        AutomationProperties.SetName(MenuToggleAllButton, MenuToggleAllText.Text);
        AutomationProperties.SetName(WidgetConnectTelegramButton, LocalizationService.T("Подключить Telegram к прокси", "Connect Telegram to proxy"));
    }

    public void UpdateTrayUpdateStatus()
    {
        var result = AppUpdateService.LastCheckResult;
        bool hasUpdate = result != null && result.UpdateAvailable;

        if (hasUpdate)
        {
            UpdateBadgeText.Text = LocalizationService.T($"Доступно обновление {result!.LatestVersion}", $"Update available {result!.LatestVersion}");
            UpdateBadgeButton.Visibility = Visibility.Visible;

            MenuUpdateButton.Visibility = Visibility.Visible;
            MenuUpdateText.Text = LocalizationService.T($"Обновить до {result.LatestVersion}", $"Update to {result.LatestVersion}");
        }
        else
        {
            UpdateBadgeButton.Visibility = Visibility.Collapsed;
            MenuUpdateButton.Visibility = Visibility.Collapsed;
        }
    }

    private void PresetPickerButton_Click(object sender, RoutedEventArgs e)
    {
        var presets = ZapretService.GetPresets();
        if (presets.Count == 0) return;

        var flyout = new MenuFlyout();
        string current = SettingsManager.Instance.LastSelectedPreset;

        foreach (var preset in presets)
        {
            var item = new MenuFlyoutItem
            {
                Text = preset.Equals(current, StringComparison.OrdinalIgnoreCase) ? $"• {preset}" : preset
            };
            item.Click += async (_, _) =>
            {
                SettingsManager.Instance.LastSelectedPreset = preset;
                SettingsManager.Save();
                UpdateUiState();

                if (ZapretService.IsRunning)
                {
                    await Task.Run(() =>
                    {
                        var gf = PresetManager.GetGameFilterConfig();
                        ZapretService.StartBypass(preset, gf.Mode);
                    });
                    DispatcherQueue.TryEnqueue(UpdateUiState);
                }
            };
            flyout.Items.Add(item);
        }

        flyout.Opening += (_, _) => _isFlyoutOpen = true;
        flyout.Closed += (_, _) => _isFlyoutOpen = false;
        flyout.ShowAt(PresetPickerButton);
    }

    private void UpdateBadgeButton_Click(object sender, RoutedEventArgs e) => OpenUpdateFromTray();
    private void MenuUpdateButton_Click(object sender, RoutedEventArgs e) => OpenUpdateFromTray();

    private void OpenUpdateFromTray()
    {
        AppWindow.Hide();
        _mainWindow.RestoreWindowPublic();
        var result = AppUpdateService.LastCheckResult;
        if (result != null && result.UpdateAvailable)
            _mainWindow.ShowUpdateModal(result);
    }

    private void PowerButton_Click(object sender, RoutedEventArgs e)
    {
        if (ZapretService.IsRunning)
        {
            ZapretService.StopBypass();
        }
        else
        {
            var activePreset = string.IsNullOrEmpty(SettingsManager.Instance.LastSelectedPreset)
                ? "general.bat"
                : SettingsManager.Instance.LastSelectedPreset;
            ZapretService.StartBypass(activePreset, PresetManager.GetGameFilterConfig().Mode);
        }
    }

    private async void TgPowerButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        _isBusy = true;
        try
        {
            if (TgWsProxyService.IsRunning)
                await TgWsProxyService.StopProxyAsync();
            else
                await TgWsProxyService.StartProxyAsync();
        }
        finally
        {
            _isBusy = false;
        }
    }

    private void OpenFullAppButton_Click(object sender, RoutedEventArgs e)
    {
        _mainWindow.RestoreWindowPublic();
        AppWindow.Hide();
    }

    private void ExitAppButton_Click(object sender, RoutedEventArgs e)
    {
        AppWindow.Hide();
        _mainWindow.ExitAppPublic();
    }

    private async void ToggleAllButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        _isBusy = true;
        try
        {
            bool isZapretRunning = ZapretService.IsRunning;
            bool isTgRunning = TgWsProxyService.IsRunning;

            if (isZapretRunning || isTgRunning)
            {
                if (isZapretRunning) ZapretService.StopBypass();
                if (isTgRunning) await TgWsProxyService.StopProxyAsync();
            }
            else
            {
                var activePreset = string.IsNullOrEmpty(SettingsManager.Instance.LastSelectedPreset)
                    ? "general.bat"
                    : SettingsManager.Instance.LastSelectedPreset;
                ZapretService.StartBypass(activePreset, PresetManager.GetGameFilterConfig().Mode);
                await TgWsProxyService.StartProxyAsync();
            }

            if (MenuPanel.Visibility == Visibility.Visible)
                AppWindow.Hide();
        }
        finally
        {
            _isBusy = false;
        }
    }

    private void OpenSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        _mainWindow.RestoreWindowPublic();
        _mainWindow.NavigateToPublic("settings");
        AppWindow.Hide();
    }

    private void ConnectTelegramButton_Click(object sender, RoutedEventArgs e)
    {
        TgWsProxyService.OpenConnectTelegramLink(out _);
        AppWindow.Hide();
    }

    private void MenuDiagnosticsButton_Click(object sender, RoutedEventArgs e)
    {
        _mainWindow.RestoreWindowPublic();
        _mainWindow.NavigateToPublic("diagnostics", "start");
        AppWindow.Hide();
    }

    public void ApplyBackdropSettings()
    {
        var type = SettingsManager.Instance.TrayBackdropType;
        var theme = SettingsManager.Instance.AppTheme;
        bool isLight = string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase);
        bool isAmoled = string.Equals(theme, "Amoled", StringComparison.OrdinalIgnoreCase);

        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        int useDark = isLight ? 0 : 1;
        DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));

        // BGR format for DWMWA_BORDER_COLOR
        int borderColor = isLight ? 0xE2DCE0 : (isAmoled ? 0x26201E : 0x332B28);
        DwmSetWindowAttribute(hWnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));

        if (type == "Acrylic")
        {
            this.SystemBackdrop = new DesktopAcrylicBackdrop();
            if (WindowBorder != null)
            {
                WindowBorder.Background = isLight
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(204, 248, 248, 250))
                    : isAmoled
                        ? new SolidColorBrush(Windows.UI.Color.FromArgb(196, 0, 0, 0))
                        : new SolidColorBrush(Windows.UI.Color.FromArgb(196, 20, 22, 26));
            }
        }
        else
        {
            this.SystemBackdrop = null;
            if (WindowBorder != null)
            {
                WindowBorder.Background = isLight
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 247, 248, 250))
                    : isAmoled
                        ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 0, 0))
                        : new SolidColorBrush(Windows.UI.Color.FromArgb(255, 20, 22, 26));
            }
        }
    }

    public void ApplyLanguage()
    {
        LocalizationService.ApplyToTree(TrayContentRoot);
        UpdateUiState();
        UpdateTrayUpdateStatus();
    }

    public void ApplyThemeSettings()
    {
        var theme = SettingsManager.Instance.AppTheme;
        ElementTheme elementTheme = string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase)
            ? ElementTheme.Light
            : ElementTheme.Dark;

        if (this.Content is FrameworkElement rootElement)
        {
            rootElement.RequestedTheme = elementTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
            rootElement.RequestedTheme = elementTheme;
        }

        ApplyBackdropSettings();
        UpdateUiState();
    }

    private async Task UpdateTrayMetricsAsync()
    {
        if (_isPingMeasuring) return;
        _isPingMeasuring = true;

        try
        {
            var dpiTask = NetworkLatencyService.MeasureHttpSniLatencyAsync("YouTube", "https://www.youtube.com/generate_204", 2000);
            int tgPort = TgWsProxyService.IsRunning
                ? TgWsProxyService.ActivePort
                : (string.Equals(SettingsManager.Instance.ProxyMode, "SOCKS5", StringComparison.OrdinalIgnoreCase)
                    ? SettingsManager.Instance.Socks5ProxyPort
                    : SettingsManager.Instance.TgWsProxyPort);
            var tgTask = NetworkLatencyService.MeasureTgProxyDcLatencyAsync("DC2", tgPort, 2000);

            await Task.WhenAll(dpiTask, tgTask);

            var dpiRes = dpiTask.Result;
            var tgRes = tgTask.Result;

            DispatcherQueue.TryEnqueue(() =>
            {
                if (TrayDpiPingText != null)
                    TrayDpiPingText.Text = ZapretService.IsRunning && dpiRes.IsSuccess ? $"{dpiRes.LatencyMs} {LocalizationService.T("мс", "ms")}" : (ZapretService.IsRunning ? dpiRes.FormattedText : LocalizationService.T("-- мс", "-- ms"));

                if (TrayTgPingText != null)
                {
                    if (!TgWsProxyService.IsRunning)
                        TrayTgPingText.Text = LocalizationService.T("-- мс", "-- ms");
                    else if (tgRes.LatencyMs >= 0)
                        TrayTgPingText.Text = $"{tgRes.LatencyMs} {LocalizationService.T("мс", "ms")}";
                    else if (tgRes.IsProxyActiveNoRtt)
                        TrayTgPingText.Text = "OK";
                    else
                        TrayTgPingText.Text = LocalizationService.T("-- мс", "-- ms");
                }
            });
        }
        finally
        {
            _isPingMeasuring = false;
        }
    }
}
