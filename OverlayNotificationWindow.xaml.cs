using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using ZapretMirrlyGUI.Services;

namespace ZapretMirrlyGUI;

public sealed partial class OverlayNotificationWindow : Window
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS
    {
        public int left;
        public int right;
        public int top;
        public int bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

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

    private delegate IntPtr SUBCLASSPROC(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, uint uIdSubclass, IntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SUBCLASSPROC pfnSubclass, uint uIdSubclass, IntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int SW_SHOWNOACTIVATE = 4;

    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    private static OverlayNotificationWindow? _instance;
    private static long _toastSequence;
    private readonly DispatcherTimer _hideTimer;
    private bool _isHiding = false;
    private readonly SUBCLASSPROC _subclassCallback;

    public OverlayNotificationWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(null);

        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);

        // Make overlay non-activating tool window so it never steals focus
        int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
        SetWindowLong(hWnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

        _subclassCallback = new SUBCLASSPROC(SubclassCallback);
        SetWindowSubclass(hWnd, _subclassCallback, 101, IntPtr.Zero);

        appWindow.TitleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        appWindow.TitleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;

        MARGINS margins = new MARGINS { left = -1, right = -1, top = -1, bottom = -1 };
        DwmExtendFrameIntoClientArea(hWnd, ref margins);

        int cornerPref = 3; // DWMWCP_ROUND
        DwmSetWindowAttribute(hWnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
            presenter.IsResizable = false;
            presenter.IsMinimizable = false;
            presenter.IsMaximizable = false;
            presenter.SetBorderAndTitleBar(true, false);
        }

        ApplyThemeInternal();

        _hideTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(3200)
        };
        _hideTimer.Tick += (s, e) =>
        {
            _hideTimer.Stop();
            StartHideAnimation();
        };

        HideStoryboard.Completed += (s, e) =>
        {
            try { appWindow.Hide(); } catch { }
            _isHiding = false;
        };
    }

    private IntPtr SubclassCallback(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, uint uIdSubclass, IntPtr dwRefData)
    {
        if (uMsg == 0x0024) // WM_GETMINMAXINFO
        {
            var mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO))!;
            mmi.ptMinTrackSize.x = 40;
            mmi.ptMinTrackSize.y = 40;
            Marshal.StructureToPtr(mmi, lParam, false);
            return IntPtr.Zero;
        }
        return DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    public static void RefreshTheme()
    {
        _instance?.ApplyThemeInternal();
    }

    private void ApplyThemeInternal()
    {
        var theme = SettingsManager.Instance.AppTheme;
        bool isLight = string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase);
        bool isAmoled = string.Equals(theme, "Amoled", StringComparison.OrdinalIgnoreCase);

        if (this.Content is FrameworkElement rootElement)
            rootElement.RequestedTheme = isLight ? ElementTheme.Light : ElementTheme.Dark;

        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        int darkMode = isLight ? 0 : 1;
        DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

        int borderColor = isLight ? 0xD9DCE2 : (isAmoled ? 0x26201E : 0x332B28);
        DwmSetWindowAttribute(hWnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
    }

    public static void ShowToast(bool dpiRunning, bool tgRunning, string subtitle = "") =>
        ShowHotKeyToast(dpiRunning, tgRunning);

    public static async void ShowHotKeyToast(bool dpiRunning, bool tgRunning)
    {
        try
        {
            long seq = Interlocked.Increment(ref _toastSequence);
            _instance ??= new OverlayNotificationWindow();
            _instance.ApplyThemeInternal();
            _instance.DisplayStatus(dpiRunning, tgRunning, dpiRunning ? "..." : "--", tgRunning ? "..." : "--");

            Task<LatencyResult>? dpiTask = dpiRunning
                ? NetworkLatencyService.MeasureHttpSniLatencyAsync("YouTube", "https://www.youtube.com/generate_204", 1800)
                : null;
            Task<LatencyResult>? tgTask = tgRunning
                ? NetworkLatencyService.MeasureTgProxyDcLatencyAsync("DC2", TgWsProxyService.ActivePort, 2200)
                : null;

            if (dpiTask != null && tgTask != null)
                await Task.WhenAll(dpiTask, tgTask);
            else if (dpiTask != null)
                await dpiTask;
            else if (tgTask != null)
                await tgTask;

            if (Volatile.Read(ref _toastSequence) != seq)
                return;

            string msUnit = LocalizationService.T("мс", "ms");
            string dpiPingText = "--";
            if (dpiRunning && dpiTask != null)
            {
                var dpiProbe = dpiTask.Result;
                dpiPingText = dpiProbe.LatencyMs >= 0 ? $"{dpiProbe.LatencyMs} {msUnit}" : "--";
            }

            string tgPingText = "--";
            if (tgRunning && tgTask != null)
            {
                var tgProbe = tgTask.Result;
                tgPingText = tgProbe.LatencyMs >= 0
                    ? $"{tgProbe.LatencyMs} {msUnit}"
                    : (tgProbe.IsProxyActiveNoRtt ? "OK" : "--");
            }

            _instance.DisplayStatus(dpiRunning, tgRunning, dpiPingText, tgPingText);
        }
        catch (Exception ex)
        {
            App.LogCrash("OverlayNotificationWindow.ShowHotKeyToast", ex);
        }
    }

    public static void ShowConnectingToast(string message = "Переподключение...")
    {
        try
        {
            Interlocked.Increment(ref _toastSequence);
            _instance ??= new OverlayNotificationWindow();
            _instance.ApplyThemeInternal();
            _instance.DisplayConnecting();
        }
        catch (Exception ex)
        {
            App.LogCrash("OverlayNotificationWindow.ShowConnectingToast", ex);
        }
    }

    public static void ShowNetworkToast(bool dpiSuccess, bool tgSuccess, string dpiPingText = "", string tgPingText = "")
    {
        try
        {
            Interlocked.Increment(ref _toastSequence);
            _instance ??= new OverlayNotificationWindow();
            _instance.ApplyThemeInternal();
            _instance.DisplayStatus(dpiSuccess, tgSuccess, dpiPingText, tgPingText);
        }
        catch (Exception ex)
        {
            App.LogCrash("OverlayNotificationWindow.ShowNetworkToast", ex);
        }
    }

    private void DisplayConnecting()
    {
        StatusPanel.Visibility = Visibility.Collapsed;
        ConnectingPanel.Visibility = Visibility.Visible;
        ConnectingRing.IsActive = true;
        SetWindowPositionAndShow(48, 48);
    }

    private void DisplayStatus(bool dpiActive, bool tgActive, string dpiPingText, string tgPingText)
    {
        var okBrush = ThemeTokens.GetBrush("StatusSuccessBrush");
        var offBrush = ThemeTokens.GetBrush("StatusDangerBrush");

        StatusPanel.Visibility = Visibility.Visible;
        ConnectingPanel.Visibility = Visibility.Collapsed;
        ConnectingRing.IsActive = false;

        DpiIconPath.Fill = dpiActive ? okBrush : offBrush;
        DpiPingText.Text = dpiActive ? (string.IsNullOrEmpty(dpiPingText) ? "--" : dpiPingText) : "--";
        DpiPingText.Foreground = dpiActive ? okBrush : offBrush;

        TgIconPath.Fill = tgActive ? okBrush : offBrush;
        TgPingText.Text = tgActive ? (string.IsNullOrEmpty(tgPingText) ? "--" : tgPingText) : "--";
        TgPingText.Foreground = tgActive ? okBrush : offBrush;

        StatusPanel.Measure(new Windows.Foundation.Size(260, 120));
        double dipWidth = Math.Max(88, Math.Ceiling(StatusPanel.DesiredSize.Width) + 8);
        double dipHeight = Math.Max(46, Math.Ceiling(StatusPanel.DesiredSize.Height) + 4);

        SetWindowPositionAndShow(dipWidth, dipHeight);
    }

    private void SetWindowPositionAndShow(double dipWidth, double dipHeight)
    {
        var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);

        uint dpi = GetDpiForWindow(hWnd);
        double scale = dpi > 0 ? dpi / 96.0 : 1.0;

        int physicalW = (int)Math.Round(dipWidth * scale);
        int physicalH = (int)Math.Round(dipHeight * scale);

        var workArea = DisplayArea.Primary.WorkArea;
        int posX = Math.Max(workArea.X + 8, workArea.X + workArea.Width - physicalW - (int)Math.Round(16 * scale));
        int posY = workArea.Y + (int)Math.Round(16 * scale);

        appWindow.MoveAndResize(new RectInt32(posX, posY, physicalW, physicalH));

        _hideTimer.Stop();
        _isHiding = false;

        ShowWindow(hWnd, SW_SHOWNOACTIVATE);
        ShowStoryboard.Begin();
        _hideTimer.Start();
    }

    private void StartHideAnimation()
    {
        if (_isHiding) return;
        _isHiding = true;
        HideStoryboard.Begin();
    }
}
