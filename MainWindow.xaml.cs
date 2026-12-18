using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using ZapretMirrlyGUI.Pages;
using ZapretMirrlyGUI.Services;

namespace ZapretMirrlyGUI;

public sealed partial class MainWindow : Window
{
    private bool _isPaneExpandedByLogo;
    private string _currentTag = "dashboard";
    private string _lastChangelogMarkdown = "";
    private PendingListsMigrationInfo? _pendingMigrationInfo;
    private bool _isApplyingMigration = false;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, uint uIdSubclass, IntPtr dwRefData);

    [DllImport("comctl32.dll", CharSet = CharSet.Auto, EntryPoint = "SetWindowSubclass")]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc callback, uint uIdSubclass, IntPtr dwRefData);

    [DllImport("comctl32.dll", CharSet = CharSet.Auto, EntryPoint = "DefSubclassProc")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    private SubclassProc? _subclassProc;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);
    private const uint WDA_NONE = 0x00000000;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    public MainWindow()
    {
        InitializeComponent();
        ApplyThemeSettings();
        ApplyBackdropSettings();
        ApplyTrayIconSettings();
        RootFrame.Navigated += (_, _) =>
        {
            if (RootFrame.Content is DependencyObject page)
                LocalizationService.ApplyToTree(page);
        };
        ApplyLanguageSettings();

        AppWindow.Title = "Zapret Mirrly GUI";

        var assetsPath = AssetsExtractor.GetAssetsPath();
        var iconPath = Path.Combine(assetsPath, "AppIcon.ico");
        if (!File.Exists(iconPath))
            iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
            AppWindow.SetIcon(iconPath);

        var logoPath = Path.Combine(assetsPath, "SidebarLogoNav.png");
        if (!File.Exists(logoPath))
            logoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "SidebarLogoNav.png");
        if (File.Exists(logoPath))
            SidebarLogo.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(logoPath));

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        uint dpi = GetDpiForWindow(hWnd);
        double scale = dpi > 0 ? dpi / 96.0 : 1.0;
        AppWindow.Resize(new Windows.Graphics.SizeInt32(
            (int)Math.Round(1280 * scale),
            (int)Math.Round(760 * scale)));

        _subclassProc = new SubclassProc(WindowSubclassCallback);
        SetWindowSubclass(hWnd, _subclassProc, 1, IntPtr.Zero);

        SetWindowDisplayAffinity(hWnd, WDA_NONE);
        InitializeTrayIcon(hWnd);

        AppWindow.Closing += AppWindow_Closing;

        var hkResult = HotKeyService.RegisterFromSettings(hWnd, SettingsManager.Instance);
        HotKeyService.OnToggleDpiHotKeyPressed += () => DispatcherQueue.TryEnqueue(ToggleDpiFromHotKey);
        HotKeyService.OnToggleTgHotKeyPressed += () => DispatcherQueue.TryEnqueue(ToggleTgFromHotKey);
        HotKeyService.OnToggleAllHotKeyPressed += () => DispatcherQueue.TryEnqueue(ToggleAllFromHotKey);
        if (hkResult.Conflicts.Count > 0)
        {
            System.Diagnostics.Debug.WriteLine($"[HotKeyService] Conflicts: {string.Join(", ", hkResult.Conflicts)}");
        }

        NetworkMonitorService.StartMonitoring();
        NetworkMonitorService.OnNetworkConnecting += msg =>
            DispatcherQueue.TryEnqueue(() => OverlayNotificationWindow.ShowConnectingToast(msg));
        NetworkMonitorService.OnNetworkResult += (dpiSuccess, tgSuccess, dpiPingText, tgPingText) =>
            DispatcherQueue.TryEnqueue(() => OverlayNotificationWindow.ShowNetworkToast(dpiSuccess, tgSuccess, dpiPingText, tgPingText));

        RootNavigationView.SelectedItem = DashboardItem;
        NavigateTo("dashboard");

        HideUpdateOverlayStoryboard.Completed += (s, e) =>
        {
            UpdateNotificationOverlay.Visibility = Visibility.Collapsed;
        };

        HideListsMigrationStoryboard.Completed += (s, e) =>
        {
            ListsMigrationOverlay.Visibility = Visibility.Collapsed;
            RootNavigationView.IsEnabled = true;
        };

        DispatcherQueue.TryEnqueue(async () =>
        {
            var pendingMigration = AssetsExtractor.GetPendingListsMigration();
            if (pendingMigration != null)
            {
                ShowListsMigrationModal(pendingMigration);
            }

            await CheckForGUIUpdatesOnStartupAsync();
            if (SettingsManager.Instance.AutoUpdateDatabase && pendingMigration == null)
            {
                await Task.Run(async () =>
                {
                    try { await ZapretService.UpdateIpsetListAsync(); } catch { }
                });
            }
        });

        if (SettingsManager.Instance.TgWsProxyEnabled && SettingsManager.Instance.TgWsProxyAutoStart)
        {
            _ = TgWsProxyService.StartProxyAsync();
        }
    }

    private IntPtr WindowSubclassCallback(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, uint uIdSubclass, IntPtr dwRefData)
    {
        if (uMsg == HotKeyService.WM_HOTKEY && HotKeyService.ProcessWndProcMessage(uMsg, wParam))
            return IntPtr.Zero;

        if (uMsg == 0x0024) // WM_GETMINMAXINFO
        {
            uint dpi = GetDpiForWindow(hWnd);
            double scale = dpi > 0 ? dpi / 96.0 : 1.0;
            var mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO))!;
            mmi.ptMinTrackSize.x = (int)Math.Round(1080 * scale);
            mmi.ptMinTrackSize.y = (int)Math.Round(640 * scale);
            Marshal.StructureToPtr(mmi, lParam, false);
            return IntPtr.Zero;
        }

        if (uMsg == WM_SIZE && wParam.ToInt32() == SIZE_MINIMIZED && SettingsManager.Instance.MinimizeToTrayOnMinimize)
        {
            AppWindow.Hide();
            return IntPtr.Zero;
        }

        if (uMsg == WM_SETTINGCHANGE && SettingsManager.Instance.MonochromeTrayIcon)
        {
            ApplyTrayIconSettings();
        }

        if (_taskbarCreatedMsg != 0 && uMsg == _taskbarCreatedMsg && _nid.hWnd != IntPtr.Zero)
        {
            if (_trayIconHandle == IntPtr.Zero)
                _trayIconHandle = LoadTrayIconHandle(GetTargetTrayIconFileName());
            _nid.hIcon = _trayIconHandle;
            Shell_NotifyIcon(NIM_ADD, ref _nid);
            return IntPtr.Zero;
        }

        if (uMsg == TRAY_CALLBACK_MSG)
        {
            int subMsg = lParam.ToInt32();
            if (subMsg == WM_LBUTTONUP || subMsg == WM_LBUTTONDBLCLK)
            {
                ShowTrayWindow(false);
                return IntPtr.Zero;
            }
            if (subMsg == WM_RBUTTONUP)
            {
                ShowTrayWindow(true);
                return IntPtr.Zero;
            }
        }

        if (uMsg == WM_COMMAND)
        {
            int commandId = wParam.ToInt32();
            if (commandId == 1001)
            {
                RestoreWindow();
                return IntPtr.Zero;
            }
            if (commandId == 1002)
            {
                ExitAppPublic();
                return IntPtr.Zero;
            }
        }

        return DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    private void ToggleDpiFromHotKey()
    {
        if (ZapretService.IsRunning)
            ZapretService.StopBypass();
        else
            ZapretService.StartBypass(SettingsManager.Instance.LastSelectedPreset, PresetManager.GetGameFilterConfig().Mode);

        string label = string.IsNullOrEmpty(HotKeyService.ActiveDpiLabel) ? "HotKey" : $"HotKey: {HotKeyService.ActiveDpiLabel}";
        OverlayNotificationWindow.ShowToast(ZapretService.IsRunning, TgWsProxyService.IsRunning, label);
    }

    private async void ToggleTgFromHotKey()
    {
        if (TgWsProxyService.IsRunning)
            await TgWsProxyService.StopProxyAsync();
        else
            await TgWsProxyService.StartProxyAsync();

        string label = string.IsNullOrEmpty(HotKeyService.ActiveTgLabel) ? "HotKey" : $"HotKey: {HotKeyService.ActiveTgLabel}";
        OverlayNotificationWindow.ShowToast(ZapretService.IsRunning, TgWsProxyService.IsRunning, label);
    }

    private async void ToggleAllFromHotKey()
    {
        if (ZapretService.IsRunning || TgWsProxyService.IsRunning)
        {
            ZapretService.StopBypass();
            await TgWsProxyService.StopProxyAsync();
        }
        else
        {
            ZapretService.StartBypass(SettingsManager.Instance.LastSelectedPreset, PresetManager.GetGameFilterConfig().Mode);
            await TgWsProxyService.StartProxyAsync();
        }

        string label = string.IsNullOrEmpty(HotKeyService.ActiveAllLabel) ? "HotKey" : $"HotKey: {HotKeyService.ActiveAllLabel}";
        OverlayNotificationWindow.ShowToast(ZapretService.IsRunning, TgWsProxyService.IsRunning, label);
    }

    private void RootNavigationView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer?.Tag is not string tag) return;

        if (string.Equals(tag, "paneToggle", StringComparison.OrdinalIgnoreCase))
        {
            _isPaneExpandedByLogo = !_isPaneExpandedByLogo;
            RootNavigationView.IsPaneOpen = _isPaneExpandedByLogo;
        }
        else if (string.Equals(tag, "update_status", StringComparison.OrdinalIgnoreCase))
        {
            UpdateStatusItem_Tapped();
        }
    }

    private void RootNavigationView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItemContainer?.Tag is string tag)
            NavigateTo(tag);
    }

    private void NavigateTo(string tag, object? parameter = null)
    {
        if (string.Equals(tag, "paneToggle", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(tag, "update_status", StringComparison.OrdinalIgnoreCase))
            return;

        var targetPage = tag switch
        {
            "dashboard" => typeof(DashboardPage),
            "settings" => typeof(SettingsPage),
            "lists" => typeof(ListsPage),
            "diagnostics" => typeof(DiagnosticsPage),
            "tgwsproxy" => typeof(TgWsProxyPage),
            "support" => typeof(SupportPage),
            _ => typeof(DashboardPage)
        };

        NavigationViewItem? navItem = tag switch
        {
            "dashboard" => DashboardItem,
            "settings" => SettingsItem,
            "lists" => ListsItem,
            "diagnostics" => DiagnosticsItem,
            "tgwsproxy" => TgWsProxyItem,
            "support" => SupportItem,
            _ => null
        };
        if (navItem != null && !ReferenceEquals(RootNavigationView.SelectedItem, navItem))
            RootNavigationView.SelectedItem = navItem;

        if (RootFrame.CurrentSourcePageType != targetPage)
        {
            _currentTag = tag;
            RootFrame.Navigate(targetPage, parameter, new EntranceNavigationTransitionInfo());
        }
        else if (parameter != null && RootFrame.Content is Page page)
        {
            if (page is DiagnosticsPage diagPage && parameter.ToString() == "start")
                diagPage.TriggerAutoStart();
        }
    }

    // --- Win32 System Tray & Window control API ---
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public int uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(int dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImage(IntPtr hInst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int NIM_ADD = 0x00000000;
    private const int NIM_MODIFY = 0x00000001;
    private const int NIM_DELETE = 0x00000002;
    private const int NIF_MESSAGE = 0x00000001;
    private const int NIF_ICON = 0x00000002;
    private const int NIF_TIP = 0x00000004;
    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x00000010;
    private const int SM_CXSMICON = 49;
    private const int SM_CYSMICON = 50;
    private const int SW_RESTORE = 9;
    private const uint WM_SIZE = 0x0005;
    private const uint WM_SETTINGCHANGE = 0x001A;
    private const int SIZE_MINIMIZED = 1;
    private const int WM_APP = 0x8000;
    private const int TRAY_CALLBACK_MSG = WM_APP + 100;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_COMMAND = 0x0111;

    private NOTIFYICONDATA _nid;
    private IntPtr _trayIconHandle = IntPtr.Zero;
    private string _activeTrayIconFile = "";
    private uint _taskbarCreatedMsg;
    private bool _forceClose = false;
    private TrayWindow? _trayWindow;

    private static bool IsWindowsTaskbarLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("SystemUsesLightTheme") is int val)
                return val == 1;
        }
        catch { }
        return false;
    }

    private static string GetTargetTrayIconFileName()
    {
        if (!SettingsManager.Instance.MonochromeTrayIcon)
            return "AppIcon.ico";

        return IsWindowsTaskbarLight() ? "AppIconMonoDark.ico" : "AppIconMonoLight.ico";
    }

    private static IntPtr LoadTrayIconHandle(string iconFileName)
    {
        var assetsPath = AssetsExtractor.GetAssetsPath();
        var iconPath = Path.Combine(assetsPath, iconFileName);
        if (!File.Exists(iconPath))
            iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", iconFileName);
        if (!File.Exists(iconPath) && !string.Equals(iconFileName, "AppIcon.ico", StringComparison.OrdinalIgnoreCase))
        {
            iconPath = Path.Combine(assetsPath, "AppIcon.ico");
            if (!File.Exists(iconPath))
                iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        }

        if (!File.Exists(iconPath))
            return IntPtr.Zero;

        int cx = Math.Max(16, GetSystemMetrics(SM_CXSMICON));
        int cy = Math.Max(16, GetSystemMetrics(SM_CYSMICON));
        return LoadImage(IntPtr.Zero, iconPath, IMAGE_ICON, cx, cy, LR_LOADFROMFILE);
    }

    private void InitializeTrayIcon(IntPtr hWnd)
    {
        _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
        string iconFile = GetTargetTrayIconFileName();
        IntPtr hIcon = LoadTrayIconHandle(iconFile);
        _trayIconHandle = hIcon;
        _activeTrayIconFile = iconFile;

        _nid = new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = hWnd,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = TRAY_CALLBACK_MSG,
            hIcon = hIcon,
            szTip = "Zapret Mirrly GUI"
        };

        Shell_NotifyIcon(NIM_ADD, ref _nid);
    }

    public void ApplyTrayIconSettings()
    {
        if (_nid.hWnd == IntPtr.Zero) return;

        string targetFile = GetTargetTrayIconFileName();
        if (string.Equals(targetFile, _activeTrayIconFile, StringComparison.OrdinalIgnoreCase) && _trayIconHandle != IntPtr.Zero)
            return;

        IntPtr newHandle = LoadTrayIconHandle(targetFile);
        if (newHandle == IntPtr.Zero) return;

        IntPtr oldHandle = _trayIconHandle;
        _trayIconHandle = newHandle;
        _activeTrayIconFile = targetFile;
        _nid.hIcon = newHandle;
        _nid.uFlags = NIF_ICON;
        Shell_NotifyIcon(NIM_MODIFY, ref _nid);
        _nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;

        if (oldHandle != IntPtr.Zero && oldHandle != newHandle)
            DestroyIcon(oldHandle);
    }

    private void RemoveTrayIcon()
    {
        if (_nid.hWnd != IntPtr.Zero)
        {
            Shell_NotifyIcon(NIM_DELETE, ref _nid);
            _nid.hWnd = IntPtr.Zero;
        }
        if (_trayIconHandle != IntPtr.Zero)
        {
            DestroyIcon(_trayIconHandle);
            _trayIconHandle = IntPtr.Zero;
        }
    }

    private void RestoreWindow()
    {
        AppWindow.Show();
        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        ShowWindow(hWnd, SW_RESTORE);
        SetForegroundWindow(hWnd);
    }

    private void AppWindow_Closing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (_forceClose)
        {
            RemoveTrayIcon();
            HotKeyService.UnregisterGlobalHotKeys();
            NetworkMonitorService.StopMonitoring();
            if (ZapretService.IsRunning) ZapretService.StopBypass();
            if (TgWsProxyService.IsRunning) TgWsProxyService.StopProxy();
            if (_trayWindow != null)
            {
                try { _trayWindow.Close(); } catch { }
            }
            Environment.Exit(0);
            return;
        }

        if (SettingsManager.Instance.MinimizeToTrayOnClose)
        {
            args.Cancel = true;
            AppWindow.Hide();
            return;
        }

        _forceClose = true;
        Close();
    }

    public void ShowTrayWindow(bool isMenuMode)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_trayWindow == null)
            {
                _trayWindow = new TrayWindow(this);
                _trayWindow.Closed += (s, e) => _trayWindow = null;
            }
            _trayWindow.ShowAndPosition(isMenuMode);
        });
    }

    public void RestoreWindowPublic() => RestoreWindow();
    public void NavigateToPublic(string tag, object? parameter = null) => NavigateTo(tag, parameter);

    public void ApplyLanguageSettings()
    {
        LocalizationService.ApplyToTree(RootGrid);

        if (RootFrame.Content is DependencyObject page)
            LocalizationService.ApplyToTree(page);

        LocalizationService.ApplyToTree(ListsMigrationOverlay);
        if (ListsMigrationOverlay.Visibility == Visibility.Visible && _pendingMigrationInfo != null)
            PopulateListsMigrationTexts(_pendingMigrationInfo);

        if (AppUpdateService.LastCheckResult != null)
        {
            UpdateSidebarStatus(AppUpdateService.LastCheckResult);
        }
        else if (UpdateStatusItem != null)
        {
            UpdateStatusItem.Content = LocalizationService.T("Версия актуальна", "Up to date");
            if (UpdateTooltipTitle != null)
                UpdateTooltipTitle.Text = LocalizationService.T("Приложение актуально", "Application is up to date");
            if (UpdateTooltipDesc != null)
                UpdateTooltipDesc.Text = LocalizationService.T(
                    $"Установлена версия Zapret Mirrly GUI v{AppUpdateService.CurrentGuiVersion}.",
                    $"Zapret Mirrly GUI v{AppUpdateService.CurrentGuiVersion} is installed.");
        }

        _trayWindow?.ApplyLanguage();
        LocalizationService.NotifyLanguageChanged();
    }

    public HotKeyRegistrationResult ApplyHotKeySettings()
    {
        return HotKeyService.ReapplyCurrentSettings(SettingsManager.Instance);
    }

    public void ExitAppPublic()
    {
        HotKeyService.UnregisterGlobalHotKeys();
        RemoveTrayIcon();
        if (ZapretService.IsRunning) ZapretService.StopBypass();
        if (TgWsProxyService.IsRunning) TgWsProxyService.StopProxy();
        if (_trayWindow != null)
        {
            try { _trayWindow.Close(); } catch { }
        }
        Environment.Exit(0);
    }

    // ── GUI Update & Changelog Modal ─────────────────────────────────────────
    private string _currentDownloadUrl = "";
    private string _latestVersionTag = "";

    private async Task CheckForGUIUpdatesOnStartupAsync()
    {
        var result = await AppUpdateService.CheckForGuiUpdatesAsync();
        UpdateSidebarStatus(result);
        _trayWindow?.UpdateTrayUpdateStatus();

        if (!SettingsManager.Instance.AutoCheckGuiUpdates)
            return;

        if (result.UpdateAvailable)
        {
            if (SettingsManager.Instance.SkippedGuiVersion == result.LatestVersion)
            {
                var timePassed = DateTime.UtcNow - SettingsManager.Instance.SkippedGuiVersionTime;
                if (timePassed.TotalDays < 7)
                    return;
            }

            ShowUpdateModal(result);
        }
    }

    public void UpdateSidebarStatus(GuiUpdateResult result)
    {
        if (result == null) return;

        if (result.UpdateAvailable)
        {
            UpdateStatusIcon.Glyph = "\uE896";
            UpdateStatusIcon.Foreground = ThemeTokens.GetBrush("StatusWarningBrush");
            UpdateStatusItem.Content = LocalizationService.T("Доступно обновление", "Update available");

            UpdateTooltipIcon.Glyph = "\uE896";
            UpdateTooltipIcon.Foreground = ThemeTokens.GetBrush("StatusWarningBrush");
            UpdateTooltipTitle.Text = LocalizationService.T("Доступна новая версия", "New version available");
            UpdateTooltipDesc.Text = LocalizationService.T(
                $"Версия {result.LatestVersion} ({(result.IsPrerelease ? "Предрелиз" : "Релиз")}) готова к загрузке.",
                $"Version {result.LatestVersion} ({(result.IsPrerelease ? "Pre-release" : "Release")}) is ready to download.");
        }
        else
        {
            UpdateStatusIcon.Glyph = "\uE930";
            UpdateStatusIcon.Foreground = ThemeTokens.GetBrush("TextSecondaryBrush");
            UpdateStatusItem.Content = LocalizationService.T($"Версия v{AppUpdateService.CurrentGuiVersion}", $"Version v{AppUpdateService.CurrentGuiVersion}");

            UpdateTooltipIcon.Glyph = "\uE930";
            UpdateTooltipIcon.Foreground = ThemeTokens.GetBrush("StatusSuccessBrush");
            UpdateTooltipTitle.Text = LocalizationService.T("Приложение актуально", "Application is up to date");
            UpdateTooltipDesc.Text = LocalizationService.T(
                $"Установлена версия Zapret Mirrly GUI v{AppUpdateService.CurrentGuiVersion}.",
                $"Zapret Mirrly GUI v{AppUpdateService.CurrentGuiVersion} is installed.");
        }
    }

    private void UpdateStatusItem_Tapped()
    {
        var result = AppUpdateService.LastCheckResult;
        if (result != null && result.UpdateAvailable)
            ShowUpdateModal(result);
        else
            ShowCurrentVersionModal();
    }

    public void ShowUpdateModal(GuiUpdateResult update)
    {
        ShowVersionModal(
            versionTag: update.LatestVersion,
            title: LocalizationService.T("Доступно обновление", "Update available"),
            changelog: update.Changelog ?? "",
            isPrerelease: update.IsPrerelease,
            isNewUpdate: true,
            downloadUrl: update.DownloadUrl);
    }

    public void ShowCurrentVersionModal()
    {
        var changelog = AppUpdateService.LastCheckResult?.Changelog;
        if (string.IsNullOrWhiteSpace(changelog))
        {
            changelog = LocalizationService.T(
                @"### Zapret Mirrly GUI v2.1.3

Изменения по сравнению с v2.1.2:
• **Сохранение и живое применение списков (`ListFileHelper`, `ListsViewModel`)**:
  - Устранена запись одиночного символа `\r` из редактора WinUI 3 без `\n` и удалена запись UTF-8 BOM (`EF BB BF`), из-за которых `winws2.exe` склеивал строки и пропускал правила.
  - Сохраняются все изменённые списки сразу с автоматическим перезапуском активного процесса `winws2.exe` или службы Windows `zapret` и честным отображением ошибок записи.
• **Выбор миграции списков при обновлении (`AssetsExtractor`, `ListsMigrationOverlay`)**:
  - Обнаружение перехода версии больше не затирает существующие списки при первом запуске и предлагает 3 варианта: сохранить текущие, обновить только системные (с сохранением `*-user.txt`) или заменить все, с автобэкапом в `LocalAppData\ZapretMirrlyGUI\backups\`.
• **Виртуализированный редактор больших списков (`ListsPage`, до 1 000 000+ строк)**:
  - Списки от 1 500 строк / 100 КБ (включая `ipset-all.txt` и пользовательские базы на 1 000 000 доменов) подгружаются лениво и потоково в фоне, а в UI отображаются страницами по 500 строк в виртуализированном `ListView` с быстрым добавлением/удалением, фоновым поиском и потоковой записью без аллокаций в LOH.",
                @"### Zapret Mirrly GUI v2.1.3

Changes since v2.1.2:
• **Reliable list saving and live apply (`ListFileHelper`, `ListsViewModel`)**:
  - Fixed WinUI 3 `TextBox` CR-only (`\r`) newlines and removed UTF-8 BOM (`EF BB BF`) writes that broke `winws2.exe` line parsing.
  - Saves all modified lists at once, restarts the active `winws2.exe` process or `zapret` Windows service automatically, and reports save/apply errors accurately.
• **Upgrade list migration choice (`AssetsExtractor`, `ListsMigrationOverlay`)**:
  - Detects version upgrades without overwriting existing lists on startup and lets you choose to keep your lists, update system lists while keeping `*-user.txt`, or replace all with automatic backup in `LocalAppData\ZapretMirrlyGUI\backups\`.
• **Paged virtualized large-list mode (`ListsPage`, up to 1,000,000+ lines)**:
  - Lists over 1,500 lines / 100 KB (including `ipset-all.txt` and 1M-domain files) load lazily via streaming I/O and render in 500-row virtualized pages with quick add/delete, background search, and zero-LOH streaming writes.");
        }

        ShowVersionModal(
            versionTag: AppUpdateService.CurrentGuiVersion,
            title: LocalizationService.T($"История версии v{AppUpdateService.CurrentGuiVersion}", $"Changelog v{AppUpdateService.CurrentGuiVersion}"),
            changelog: changelog,
            isPrerelease: false,
            isNewUpdate: false,
            downloadUrl: null);
    }

    public void ShowVersionModal(string versionTag, string title, string changelog, bool isPrerelease, bool isNewUpdate, string? downloadUrl)
    {
        _currentDownloadUrl = downloadUrl ?? "";
        _latestVersionTag = versionTag;
        _lastChangelogMarkdown = changelog ?? "";

        LocalizationService.ApplyToTree(UpdateNotificationOverlay);
        if (UpdateModalTitleText != null) UpdateModalTitleText.Text = title;
        if (UpdateTagNameText != null) UpdateTagNameText.Text = LocalizationService.T($"Версия {versionTag}", $"Version {versionTag}");
        PopulateRichTextBlockWithMarkdown(UpdateChangelogText, _lastChangelogMarkdown);

        if (isPrerelease)
        {
            if (UpdateStableBadge != null) UpdateStableBadge.Visibility = Visibility.Collapsed;
            if (UpdatePrereleaseBadge != null) UpdatePrereleaseBadge.Visibility = Visibility.Visible;
        }
        else
        {
            if (UpdateStableBadge != null) UpdateStableBadge.Visibility = Visibility.Visible;
            if (UpdatePrereleaseBadge != null) UpdatePrereleaseBadge.Visibility = Visibility.Collapsed;
        }

        if (isNewUpdate)
        {
            if (InstallUpdateButton != null) InstallUpdateButton.Visibility = Visibility.Visible;
            if (SkipVersionButton != null) SkipVersionButton.Visibility = Visibility.Visible;
            if (CloseUpdateOverlayButtonText != null) CloseUpdateOverlayButtonText.Text = LocalizationService.T("Позже", "Later");
        }
        else
        {
            if (InstallUpdateButton != null) InstallUpdateButton.Visibility = Visibility.Collapsed;
            if (SkipVersionButton != null) SkipVersionButton.Visibility = Visibility.Collapsed;
            if (CloseUpdateOverlayButtonText != null) CloseUpdateOverlayButtonText.Text = LocalizationService.T("Закрыть", "Close");
        }

        UpdateNotificationOverlay.Visibility = Visibility.Visible;
        if (AccessibilityService.AreAnimationsEnabled())
        {
            ShowUpdateOverlayStoryboard.Begin();
        }
        else
        {
            UpdateNotificationOverlay.Opacity = 1.0;
            UpdateCardScale.ScaleX = 1.0;
            UpdateCardScale.ScaleY = 1.0;
            UpdateCardTranslate.Y = 0;
        }
        DispatcherQueue.TryEnqueue(() =>
        {
            Control? focusTarget = (InstallUpdateButton != null && InstallUpdateButton.Visibility == Visibility.Visible)
                ? InstallUpdateButton
                : CloseUpdateOverlayButton;
            focusTarget?.Focus(FocusState.Programmatic);
        });
    }

    private void UpdateNotificationOverlay_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape && UpdateNotificationOverlay.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            HideUpdateModal();
        }
    }

    private void HideUpdateModal()
    {
        if (AccessibilityService.AreAnimationsEnabled())
        {
            HideUpdateOverlayStoryboard.Begin();
        }
        else
        {
            UpdateNotificationOverlay.Opacity = 0.0;
            UpdateNotificationOverlay.Visibility = Visibility.Collapsed;
        }
    }

    private void DownloadUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_currentDownloadUrl))
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = _currentDownloadUrl,
                    UseShellExecute = true
                });
            }
            catch { }
        }
        HideUpdateModal();
    }

    private void SkipVersion_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_latestVersionTag))
        {
            SettingsManager.Instance.SkippedGuiVersion = _latestVersionTag;
            SettingsManager.Instance.SkippedGuiVersionTime = DateTime.UtcNow;
            SettingsManager.Save();
        }
        HideUpdateModal();
    }

    private void CloseUpdateOverlay_Click(object sender, RoutedEventArgs e) => HideUpdateModal();

    // ── Upgrade Lists Migration Modal ────────────────────────────────────────

    private void ShowListsMigrationModal(PendingListsMigrationInfo info)
    {
        _pendingMigrationInfo = info;
        LocalizationService.ApplyToTree(ListsMigrationOverlay);
        PopulateListsMigrationTexts(info);

        KeepListsMigrationButton.IsEnabled = true;
        UpdateSystemListsMigrationButton.IsEnabled = true;
        ReplaceAllListsMigrationButton.IsEnabled = true;

        RootNavigationView.IsEnabled = false;
        ListsMigrationOverlay.Visibility = Visibility.Visible;

        if (AccessibilityService.AreAnimationsEnabled())
        {
            ShowListsMigrationStoryboard.Begin();
        }
        else
        {
            ListsMigrationOverlay.Opacity = 1.0;
            ListsMigrationCardScale.ScaleX = 1.0;
            ListsMigrationCardScale.ScaleY = 1.0;
            ListsMigrationCardTranslate.Y = 0;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            KeepListsMigrationButton?.Focus(FocusState.Programmatic);
        });
    }

    private void PopulateListsMigrationTexts(PendingListsMigrationInfo info)
    {
        string fromLabel = string.Equals(info.PreviousVersion, "previous", StringComparison.OrdinalIgnoreCase)
            ? LocalizationService.T("предыдущей версии", "previous version")
            : $"v{info.PreviousVersion}";

        ListsMigrationTitleText.Text = LocalizationService.T(
            "Обнаружено обновление программы",
            "Application update detected");
        ListsMigrationVersionText.Text = LocalizationService.T(
            $"Переход с {fromLabel} на v{info.CurrentVersion}",
            $"Upgraded from {fromLabel} to v{info.CurrentVersion}");
        ListsMigrationBadgeText.Text = LocalizationService.T("СПИСКИ", "LISTS");

        ListsMigrationSummaryText.Text = LocalizationService.T(
            "Ваши текущие файлы списков отличаются от файлов из новой версии. Выберите, как поступить со списками доменов и IP:",
            "Your current list files differ from the ones bundled with this update. Choose how to handle domain and IP lists:");

        var lines = new System.Collections.Generic.List<string>();
        if (info.DifferingSystemLists.Count > 0)
        {
            lines.Add(LocalizationService.T(
                $"Системные списки с отличиями ({info.DifferingSystemLists.Count}): {string.Join(", ", info.DifferingSystemLists)}",
                $"System lists with changes ({info.DifferingSystemLists.Count}): {string.Join(", ", info.DifferingSystemLists)}"));
        }
        if (info.ExistingUserLists.Count > 0)
        {
            lines.Add(LocalizationService.T(
                $"Пользовательские списки ({info.ExistingUserLists.Count}): {string.Join(", ", info.ExistingUserLists)}",
                $"User lists ({info.ExistingUserLists.Count}): {string.Join(", ", info.ExistingUserLists)}"));
        }
        if (lines.Count == 0)
        {
            lines.Add(info.TargetListsDirectory);
        }
        ListsMigrationFilesText.Text = string.Join(Environment.NewLine, lines);

        ListsMigrationBackupNoteText.Text = LocalizationService.T(
            "Перед обновлением или заменой предыдущие списки автоматически сохраняются в LocalAppData\\ZapretMirrlyGUI\\backups.",
            "Before updating or replacing, existing lists are backed up automatically to LocalAppData\\ZapretMirrlyGUI\\backups.");

        KeepListsMigrationButtonText.Text = LocalizationService.T(
            "Сохранить мои списки (рекомендуется)",
            "Keep my current lists (recommended)");
        UpdateSystemListsMigrationButtonText.Text = LocalizationService.T(
            "Обновить системные, оставить мои (*-user.txt)",
            "Update system lists, keep mine (*-user.txt)");
        ReplaceAllListsMigrationButtonText.Text = LocalizationService.T(
            "Заменить все на новые из обновления",
            "Replace all with lists from update");
    }

    private void HideListsMigrationModal()
    {
        if (AccessibilityService.AreAnimationsEnabled())
        {
            HideListsMigrationStoryboard.Begin();
        }
        else
        {
            ListsMigrationOverlay.Opacity = 0.0;
            ListsMigrationOverlay.Visibility = Visibility.Collapsed;
            RootNavigationView.IsEnabled = true;
        }
    }

    private void ListsMigrationOverlay_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape &&
            ListsMigrationOverlay.Visibility == Visibility.Visible &&
            !_isApplyingMigration)
        {
            e.Handled = true;
            _ = ExecuteListsMigrationAsync(ListsMigrationAction.KeepAllExisting);
        }
    }

    private void KeepListsMigration_Click(object sender, RoutedEventArgs e) =>
        _ = ExecuteListsMigrationAsync(ListsMigrationAction.KeepAllExisting);

    private void UpdateSystemListsMigration_Click(object sender, RoutedEventArgs e) =>
        _ = ExecuteListsMigrationAsync(ListsMigrationAction.UpdateSystemKeepUser);

    private void ReplaceAllListsMigration_Click(object sender, RoutedEventArgs e) =>
        _ = ExecuteListsMigrationAsync(ListsMigrationAction.ReplaceAllWithNew);

    private async Task ExecuteListsMigrationAsync(ListsMigrationAction action)
    {
        if (_isApplyingMigration) return;
        _isApplyingMigration = true;

        KeepListsMigrationButton.IsEnabled = false;
        UpdateSystemListsMigrationButton.IsEnabled = false;
        ReplaceAllListsMigrationButton.IsEnabled = false;

        string? backupPath = null;
        string? error = null;
        bool ok = false;

        try
        {
            ok = await Task.Run(() => AssetsExtractor.ApplyListsMigration(action, out backupPath, out error));
        }
        catch (Exception ex)
        {
            error = ex.Message;
            ok = false;
        }
        finally
        {
            _pendingMigrationInfo = null;
            _isApplyingMigration = false;
            HideListsMigrationModal();
        }

        if (RootFrame.Content is ListsPage listsPage)
        {
            listsPage.ReloadListsAfterMigration();
        }

        if (ok)
        {
            string doneMsg = action switch
            {
                ListsMigrationAction.KeepAllExisting => LocalizationService.T("Текущие списки сохранены", "Current lists preserved"),
                ListsMigrationAction.UpdateSystemKeepUser => LocalizationService.T("Системные списки обновлены, пользовательские сохранены", "System lists updated, user lists preserved"),
                _ => LocalizationService.T("Списки заменены на новые из обновления", "Lists replaced with update defaults")
            };
            AccessibilityService.Announce(RootNavigationView, doneMsg);
        }
        else if (!string.IsNullOrWhiteSpace(error))
        {
            try
            {
                var errDialog = new ContentDialog
                {
                    Title = LocalizationService.T("Ошибка применения списков", "Failed to apply lists"),
                    Content = error,
                    CloseButtonText = LocalizationService.T("Закрыть", "Close"),
                    XamlRoot = RootGrid.XamlRoot
                };
                await errDialog.ShowAsync();
            }
            catch { }
        }
    }

    private void PopulateRichTextBlockWithMarkdown(RichTextBlock rtb, string markdown)
    {
        rtb.Blocks.Clear();
        if (string.IsNullOrEmpty(markdown)) return;

        var primaryBrush = ThemeTokens.GetBrush("TextPrimaryBrush");
        var secondaryBrush = ThemeTokens.GetBrush("TextSecondaryBrush");
        var accentBrush = ThemeTokens.GetBrush("BrandAccentBrush");
        var linkBrush = ThemeTokens.GetBrush("StatusInfoBrush");
        var ruleBrush = ThemeTokens.GetBrush("HairlineBorderBrush");

        var lines = markdown.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        Paragraph? currentParagraph = null;

        foreach (var line in lines)
        {
            var trimmedLine = line.Trim();

            if (trimmedLine.StartsWith(">"))
            {
                string quoteText = trimmedLine.TrimStart('>').Trim();
                var quoteParagraph = new Paragraph { Margin = new Thickness(12, 6, 0, 6) };
                quoteParagraph.Inlines.Add(new Run { Text = "┃  ", FontWeight = FontWeights.Bold, Foreground = accentBrush });
                var quoteContent = new Italic { Foreground = secondaryBrush };
                ParseInlineMarkdown(quoteContent.Inlines, quoteText, accentBrush, linkBrush);
                quoteParagraph.Inlines.Add(quoteContent);
                rtb.Blocks.Add(quoteParagraph);
                currentParagraph = null;
                continue;
            }

            if (trimmedLine.StartsWith("#"))
            {
                int depth = 0;
                while (depth < trimmedLine.Length && trimmedLine[depth] == '#') depth++;
                string headerText = trimmedLine.Substring(depth).Trim();

                var headerParagraph = new Paragraph { Margin = new Thickness(0, depth == 1 ? 12 : 8, 0, 4) };
                headerParagraph.Inlines.Add(new Run
                {
                    Text = headerText,
                    FontSize = depth == 1 ? 15.5 : (depth == 2 ? 14 : 13),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = primaryBrush
                });
                rtb.Blocks.Add(headerParagraph);
                currentParagraph = null;
                continue;
            }

            if (trimmedLine == "---" || trimmedLine == "***")
            {
                var ruleParagraph = new Paragraph { Margin = new Thickness(0, 10, 0, 10) };
                ruleParagraph.Inlines.Add(new InlineUIContainer
                {
                    Child = new Border
                    {
                        Height = 1,
                        Background = ruleBrush,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Width = rtb.ActualWidth > 0 ? rtb.ActualWidth : 540
                    }
                });
                rtb.Blocks.Add(ruleParagraph);
                currentParagraph = null;
                continue;
            }

            if (trimmedLine.StartsWith("* ") || trimmedLine.StartsWith("- ") || trimmedLine.StartsWith("• "))
            {
                var itemText = trimmedLine.Substring(2).Trim();
                var listParagraph = new Paragraph { Margin = new Thickness(14, 3, 0, 3) };
                listParagraph.Inlines.Add(new Run { Text = "•  ", FontWeight = FontWeights.Bold, Foreground = accentBrush });
                ParseInlineMarkdown(listParagraph.Inlines, itemText, accentBrush, linkBrush);
                rtb.Blocks.Add(listParagraph);
                currentParagraph = null;
                continue;
            }

            if (trimmedLine.Length > 2 && char.IsDigit(trimmedLine[0]))
            {
                int dotIndex = trimmedLine.IndexOf('.');
                if (dotIndex > 0 && dotIndex < trimmedLine.Length - 1 && trimmedLine[dotIndex + 1] == ' ' && IsAllDigits(trimmedLine.Substring(0, dotIndex)))
                {
                    var numberPrefix = trimmedLine.Substring(0, dotIndex + 2);
                    var itemText = trimmedLine.Substring(dotIndex + 2).Trim();
                    var listParagraph = new Paragraph { Margin = new Thickness(14, 3, 0, 3) };
                    listParagraph.Inlines.Add(new Run { Text = numberPrefix + " ", FontWeight = FontWeights.Bold, Foreground = accentBrush });
                    ParseInlineMarkdown(listParagraph.Inlines, itemText, accentBrush, linkBrush);
                    rtb.Blocks.Add(listParagraph);
                    currentParagraph = null;
                    continue;
                }
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                currentParagraph = null;
                continue;
            }

            if (currentParagraph == null)
            {
                currentParagraph = new Paragraph { Margin = new Thickness(0, 4, 0, 4) };
                rtb.Blocks.Add(currentParagraph);
            }
            else
            {
                currentParagraph.Inlines.Add(new LineBreak());
            }

            ParseInlineMarkdown(currentParagraph.Inlines, line, accentBrush, linkBrush);
        }
    }

    private void ParseInlineMarkdown(InlineCollection inlines, string text, Brush codeBrush, Brush linkBrush)
    {
        if (string.IsNullOrEmpty(text)) return;

        int i = 0;
        while (i < text.Length)
        {
            if (text[i] == '`')
            {
                int end = text.IndexOf('`', i + 1);
                if (end != -1)
                {
                    inlines.Add(new Run
                    {
                        Text = text.Substring(i + 1, end - (i + 1)),
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 12,
                        Foreground = codeBrush
                    });
                    i = end + 1;
                    continue;
                }
            }

            if (text[i] == '[')
            {
                int endText = text.IndexOf("](", i + 1);
                if (endText != -1)
                {
                    int endUrl = text.IndexOf(')', endText + 2);
                    if (endUrl != -1)
                    {
                        var linkText = text.Substring(i + 1, endText - (i + 1));
                        var urlStr = text.Substring(endText + 2, endUrl - (endText + 2));
                        try
                        {
                            var hyperlink = new Hyperlink { NavigateUri = new Uri(urlStr), Foreground = linkBrush };
                            hyperlink.Inlines.Add(new Run { Text = linkText });
                            inlines.Add(hyperlink);
                            i = endUrl + 1;
                            continue;
                        }
                        catch { }
                    }
                }
            }

            if (text.Substring(i).StartsWith("**"))
            {
                int end = text.IndexOf("**", i + 2);
                if (end != -1)
                {
                    var bold = new Bold();
                    ParseInlineMarkdown(bold.Inlines, text.Substring(i + 2, end - (i + 2)), codeBrush, linkBrush);
                    inlines.Add(bold);
                    i = end + 2;
                    continue;
                }
            }

            if (text.Substring(i).StartsWith("__"))
            {
                int end = text.IndexOf("__", i + 2);
                if (end != -1)
                {
                    var bold = new Bold();
                    ParseInlineMarkdown(bold.Inlines, text.Substring(i + 2, end - (i + 2)), codeBrush, linkBrush);
                    inlines.Add(bold);
                    i = end + 2;
                    continue;
                }
            }

            int nextSpecial = -1;
            for (int k = i + 1; k < text.Length; k++)
            {
                if (text[k] == '*' || text[k] == '_' || text[k] == '`' || text[k] == '[')
                {
                    nextSpecial = k;
                    break;
                }
            }

            if (nextSpecial == -1)
            {
                inlines.Add(new Run { Text = text.Substring(i) });
                break;
            }

            inlines.Add(new Run { Text = text.Substring(i, nextSpecial - i) });
            i = nextSpecial;
        }
    }

    private static bool IsAllDigits(string str)
    {
        if (string.IsNullOrEmpty(str)) return false;
        foreach (char c in str)
        {
            if (!char.IsDigit(c)) return false;
        }
        return true;
    }

    public void ApplyBackdropSettings()
    {
        var type = SettingsManager.Instance.AppBackdropType;
        var theme = SettingsManager.Instance.AppTheme;

        if (type == "Mica")
        {
            var kind = string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase)
                ? Microsoft.UI.Composition.SystemBackdrops.MicaKind.Base
                : Microsoft.UI.Composition.SystemBackdrops.MicaKind.BaseAlt;
            this.SystemBackdrop = new MicaBackdrop { Kind = kind };
            if (RootGrid != null)
                RootGrid.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }
        else if (type == "Acrylic")
        {
            this.SystemBackdrop = new DesktopAcrylicBackdrop();
            if (RootGrid != null)
                RootGrid.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }
        else
        {
            this.SystemBackdrop = null;
            if (RootGrid != null)
            {
                if (string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase))
                    RootGrid.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 244, 245, 247));
                else if (string.Equals(theme, "Amoled", StringComparison.OrdinalIgnoreCase))
                    RootGrid.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 0, 0));
                else
                    RootGrid.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 18, 19, 22));
            }
        }

        _trayWindow?.ApplyBackdropSettings();
    }

    private void ApplyThemeResources()
    {
        var theme = SettingsManager.Instance.AppTheme;
        var backdrop = SettingsManager.Instance.AppBackdropType;
        bool isAmoled = string.Equals(theme, "Amoled", StringComparison.OrdinalIgnoreCase);

        void ApplyToDictionary(ResourceDictionary dict)
        {
            if (isAmoled)
            {
                dict["WindowBackgroundBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 0, 0));
                dict["TrayWindowBackground"] = new SolidColorBrush(Windows.UI.Color.FromArgb(230, 0, 0, 0));
                dict["TrayWindowOpaqueBackground"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 0, 0));
                dict["SurfaceCardBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 10, 10, 12));
                dict["CardBackgroundBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 10, 10, 12));
                dict["CardBorderBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 30, 32, 38));
                dict["HairlineBorderBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 26, 28, 34));
                dict["SurfaceElevatedBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 17, 18, 22));
                dict["WidgetCardBackgroundBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 17, 18, 22));
                dict["WidgetCardBorderBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 34, 36, 44));
                dict["SurfaceSubtleBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 8, 9, 12));
                dict["ConsoleBackgroundBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 0, 0));
                dict["ConsoleBorderBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 24, 26, 32));
                dict["SecondaryBtnBackgroundBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 15, 16, 20));
                dict["SecondaryBtnPointerOverBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 24, 26, 32));
                dict["SecondaryBtnPressedBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 10, 11, 14));
                dict["SecondaryBtnBorderBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 36, 39, 48));

                var navColor = (backdrop == "Mica" || backdrop == "Acrylic")
                    ? Microsoft.UI.Colors.Transparent
                    : Windows.UI.Color.FromArgb(255, 0, 0, 0);
                SetNavBg(dict, new SolidColorBrush(navColor));
            }
            else
            {
                dict["WindowBackgroundBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 18, 19, 22));
                dict["TrayWindowBackground"] = new SolidColorBrush(Windows.UI.Color.FromArgb(216, 22, 24, 28));
                dict["TrayWindowOpaqueBackground"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 20, 22, 26));
                dict["SurfaceCardBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 24, 26, 31));
                dict["CardBackgroundBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 24, 26, 31));
                dict["CardBorderBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 40, 43, 51));
                dict["HairlineBorderBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 37, 40, 48));
                dict["SurfaceElevatedBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 31, 34, 41));
                dict["WidgetCardBackgroundBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 31, 34, 41));
                dict["WidgetCardBorderBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 46, 50, 59));
                dict["SurfaceSubtleBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 20, 22, 27));
                dict["ConsoleBackgroundBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 13, 14, 18));
                dict["ConsoleBorderBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 34, 37, 45));
                dict["SecondaryBtnBackgroundBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 32, 35, 42));
                dict["SecondaryBtnPointerOverBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 40, 44, 53));
                dict["SecondaryBtnPressedBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 26, 29, 35));
                dict["SecondaryBtnBorderBrush"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 50, 54, 66));

                SetNavBg(dict, new SolidColorBrush(Microsoft.UI.Colors.Transparent));
            }
        }

        if (Application.Current.Resources.ThemeDictionaries.TryGetValue("Dark", out object? darkObj) && darkObj is ResourceDictionary darkDict)
            ApplyToDictionary(darkDict);
        if (Application.Current.Resources.ThemeDictionaries.TryGetValue("Default", out object? defaultObj) && defaultObj is ResourceDictionary defaultDict)
            ApplyToDictionary(defaultDict);
    }

    private static void SetNavBg(ResourceDictionary dict, SolidColorBrush brush)
    {
        dict["NavigationViewContentBackground"] = brush;
        dict["NavigationViewContentGridBackground"] = brush;
        dict["NavigationViewPaneBackground"] = brush;
        dict["NavigationViewExpandedPaneBackground"] = brush;
        dict["NavigationViewDefaultPaneBackground"] = brush;
        dict["NavigationViewListBackground"] = brush;
        dict["ApplicationPageBackgroundThemeBrush"] = brush;
        dict["TabViewBackground"] = brush;
        dict["TabViewContentBackground"] = brush;
        dict["TabViewHeaderBackground"] = brush;
        dict["TabViewItemHeaderBackground"] = brush;
        dict["TabViewItemHeaderBackgroundSelected"] = brush;
        dict["TabViewItemHeaderBackgroundPointerOver"] = brush;
        dict["TabViewItemHeaderBackgroundPressed"] = brush;
    }

    public void ApplyThemeSettings()
    {
        var theme = SettingsManager.Instance.AppTheme;
        bool isLight = string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase);
        ElementTheme elementTheme = isLight ? ElementTheme.Light : ElementTheme.Dark;

        ApplyThemeResources();

        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        int useDark = isLight ? 0 : 1;
        DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));

        if (this.Content is FrameworkElement rootElement)
        {
            rootElement.RequestedTheme = elementTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
            rootElement.RequestedTheme = elementTheme;
        }

        ApplyBackdropSettings();
        ApplyTrayIconSettings();

        if (AppUpdateService.LastCheckResult != null)
            UpdateSidebarStatus(AppUpdateService.LastCheckResult);

        if (!string.IsNullOrEmpty(_lastChangelogMarkdown) && UpdateNotificationOverlay.Visibility == Visibility.Visible)
            PopulateRichTextBlockWithMarkdown(UpdateChangelogText, _lastChangelogMarkdown);

        if (_trayWindow != null)
        {
            try { _trayWindow.ApplyThemeSettings(); } catch { }
        }

        OverlayNotificationWindow.RefreshTheme();
    }
}
