using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ZapretMirrlyGUI.Setup;

public partial class MainWindow : Window
{
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private enum ScreenMode { Welcome, Unsupported, Progress, Done, Uninstall }

    private readonly bool _isPreview;
    private readonly string? _uninstallTargetDir;
    private ScreenMode _mode;
    private bool _ru;
    private bool _installSucceeded = false;
    private bool _uninstalledDone = false;
    private SystemChecks.PreflightReport _report;
    private CancellationTokenSource? _cts;

    public MainWindow(bool startInUninstall, string? previewView = null)
    {
        InitializeComponent();

        _ru = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase);
        _isPreview = !string.IsNullOrWhiteSpace(previewView);
        _report = SystemChecks.InspectSystem();

        LoadEmbeddedLogo();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int pref = DWMWCP_ROUND;
            try { DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)); } catch { }
        };

        string? existingDir = InstallEngine.TryGetExistingInstallDirectory();
        string defaultDir = existingDir ?? InstallEngine.GetDefaultInstallDirectory();
        _uninstallTargetDir = existingDir;
        InstallPathBox.Text = defaultDir;

        if (!string.IsNullOrWhiteSpace(previewView))
        {
            switch (previewView!.Trim().ToLowerInvariant())
            {
                case "progress":
                    SwitchMode(ScreenMode.Progress);
                    ProgressBarPreview();
                    break;
                case "done":
                    _installSucceeded = true;
                    DoneBodyText.Text = _ru ? "Zapret Mirrly GUI установлен в C:\\Program Files\\Zapret Mirrly GUI." : "Zapret Mirrly GUI installed to C:\\Program Files\\Zapret Mirrly GUI.";
                    SwitchMode(ScreenMode.Done);
                    break;
                case "uninstall":
                    UninstallPathText.Text = defaultDir;
                    SwitchMode(ScreenMode.Uninstall);
                    break;
                case "unsupported":
                    SwitchMode(ScreenMode.Unsupported);
                    break;
                default:
                    SwitchMode(ScreenMode.Welcome);
                    break;
            }
        }
        else if (startInUninstall)
        {
            UninstallPathText.Text = existingDir ?? "";
            SwitchMode(ScreenMode.Uninstall);
        }
        else if (!_report.IsOsSupported)
        {
            SwitchMode(ScreenMode.Unsupported);
        }
        else
        {
            SwitchMode(ScreenMode.Welcome);
        }

        ApplyLocalization();
    }

    private void ProgressBarPreview()
    {
        InstallProgressBar.Value = 64;
        ProgressPercentText.Text = "64%";
        ProgressStatusText.Text = _ru ? "Распаковка файлов приложения..." : "Extracting application files...";
    }

    private void LoadEmbeddedLogo()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ZapretMirrlyGUI.Setup.Logo.png");
            if (stream == null) return;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = stream;
            bmp.EndInit();
            bmp.Freeze();
            LogoImage.Source = bmp;
        }
        catch { }
    }

    private void SwitchMode(ScreenMode mode)
    {
        _mode = mode;
        WelcomeView.Visibility = mode == ScreenMode.Welcome ? Visibility.Visible : Visibility.Collapsed;
        UnsupportedView.Visibility = mode == ScreenMode.Unsupported ? Visibility.Visible : Visibility.Collapsed;
        ProgressView.Visibility = mode == ScreenMode.Progress ? Visibility.Visible : Visibility.Collapsed;
        DoneView.Visibility = mode == ScreenMode.Done ? Visibility.Visible : Visibility.Collapsed;
        UninstallView.Visibility = mode == ScreenMode.Uninstall ? Visibility.Visible : Visibility.Collapsed;
        RefreshButtonsAndStatus();

        Dispatcher.BeginInvoke(new Action(() =>
        {
            switch (mode)
            {
                case ScreenMode.Progress:
                    if (SecondaryFooterButton.IsEnabled && SecondaryFooterButton.Visibility == Visibility.Visible)
                        SecondaryFooterButton.Focus();
                    break;
                case ScreenMode.Done:
                    RaiseLiveRegionChanged(DoneTitleText);
                    PrimaryFooterButton.Focus();
                    break;
                case ScreenMode.Unsupported:
                    PrimaryFooterButton.Focus();
                    break;
                case ScreenMode.Uninstall:
                    RemoveUserDataCheck.Focus();
                    break;
            }
        }), DispatcherPriority.Loaded);
    }

    private static void RaiseLiveRegionChanged(UIElement? element)
    {
        if (element == null) return;
        UIElementAutomationPeer.FromElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void ApplyLocalization()
    {
        LangSwitchText.Text = _ru ? "RU" : "EN";
        BrandSubtitleText.Text = _ru
            ? "Установщик и система проверки среды Windows"
            : "Installer & Windows environment preflight";

        PreflightHeader.Text = _ru ? "ПРОВЕРКА СИСТЕМЫ" : "SYSTEM PREFLIGHT";
        OsCheckLabel.Text = _ru
            ? "Операционная система (требуется Win10 1809+ x64)"
            : "Operating system (requires Win10 1809+ x64)";
        VcCheckLabel.Text = "Microsoft Visual C++ 2015-2022 Redistributable (x64)";
        BfeCheckLabel.Text = _ru
            ? "Служба базовой фильтрации Windows (BFE)"
            : "Windows Base Filtering Engine service (BFE)";

        InstallPathHeader.Text = _ru ? "ПАПКА УСТАНОВКИ" : "INSTALL FOLDER";
        BrowseButtonText.Text = _ru ? "Обзор..." : "Browse...";

        AutomationProperties.SetName(LangSwitchButton, _ru
            ? "Переключить язык интерфейса на английский (RU/EN)"
            : "Switch interface language to Russian (RU/EN)");
        AutomationProperties.SetName(MinimizeButton, _ru ? "Свернуть" : "Minimize");
        AutomationProperties.SetName(CloseButton, _ru ? "Закрыть" : "Close");
        AutomationProperties.SetName(InstallPathBox, _ru ? "Папка установки" : "Install folder");
        AutomationProperties.SetName(BrowsePathButton, _ru ? "Выбрать папку установки" : "Browse install folder");
        AutomationProperties.SetName(InstallProgressBar, _ru ? "Прогресс установки" : "Installation progress");
        OptionsHeader.Text = _ru ? "ПАРАМЕТРЫ" : "OPTIONS";
        InstallVcCheck.Content = _ru ? "Установить VC++ x64 при отсутствии" : "Install VC++ x64 if missing";
        DesktopShortcutCheck.Content = _ru ? "Создать ярлык на Рабочем столе" : "Create Desktop shortcut";
        StartMenuShortcutCheck.Content = _ru ? "Добавить ярлыки в меню Пуск" : "Create Start Menu shortcuts";
        RunAtStartupCheck.Content = _ru ? "Запускать вместе с Windows" : "Run at Windows startup";

        UnsupportedTitle.Text = _ru ? "Операционная система не поддерживается" : "Unsupported Operating System";
        UnsupportedDetectedText.Text = _ru
            ? $"Обнаружено: Windows {_report.OsMajor}.{_report.OsMinor} (сборка {_report.OsBuild}), x64: {(_report.Is64BitOs ? "Да" : "Нет")}"
            : $"Detected: Windows {_report.OsMajor}.{_report.OsMinor} (build {_report.OsBuild}), x64: {(_report.Is64BitOs ? "Yes" : "No")}";
        UnsupportedReasonText.Text = _ru
            ? "Zapret Mirrly GUI v2.1.2 требует Windows 10 версии 1809 (сборка 17763) или выше (64-bit x64), либо Windows 11 x64. Компоненты WinUI 3, .NET 10, Mirrlyengine V6 и winws2.exe не могут работать на Windows 7 / 8 / 8.1 и 32-разрядных системах."
            : "Zapret Mirrly GUI v2.1.2 requires Windows 10 1809 (build 17763) or later (64-bit x64), or Windows 11 x64. WinUI 3, .NET 10, Mirrlyengine V6, and winws2.exe cannot run on Windows 7 / 8 / 8.1 or 32-bit OS.";

        UninstallTitleText.Text = _ru ? "Удаление Zapret Mirrly GUI" : "Uninstall Zapret Mirrly GUI";
        UninstallDescText.Text = _ru
            ? "Установщик остановит службу zapret, выгрузит драйвер WinDivert, очистит %ProgramData%\\ZapretMirrlyGUI, удалит ярлыки и файлы приложения."
            : "Setup will stop the zapret service, unload WinDivert, clean %ProgramData%\\ZapretMirrlyGUI, and remove shortcuts and application files.";
        if (!_isPreview && _mode == ScreenMode.Uninstall && string.IsNullOrWhiteSpace(_uninstallTargetDir))
        {
            UninstallPathText.Text = _ru
                ? "Установленный каталог не найден или защищён от удаления."
                : "Installed directory was not found or is protected from removal.";
        }
        else if (!_isPreview && _mode == ScreenMode.Uninstall && !string.IsNullOrWhiteSpace(_uninstallTargetDir))
        {
            UninstallPathText.Text = _uninstallTargetDir;
        }
        RemoveUserDataCheck.Content = _ru
            ? "Также удалить пользовательские настройки и списки доменов (%LocalAppData%)"
            : "Also remove user settings and custom domain lists (%LocalAppData%)";

        LaunchAfterFinishCheck.Content = _ru
            ? "Запустить Zapret Mirrly GUI сразу после закрытия установщика"
            : "Launch Zapret Mirrly GUI after closing Setup";

        ProgressTitleText.Text = _ru ? "Выполняется установка..." : "Installing Zapret Mirrly GUI...";
        if (_isPreview && _mode == ScreenMode.Done)
        {
            DoneTitleText.Text = _ru ? "Установка завершена" : "Installation completed";
            DoneTitleText.Foreground = (Brush)Application.Current.Resources["SuccessBrush"];
            DoneBodyText.Text = _ru
                ? "Zapret Mirrly GUI установлен в C:\\Program Files\\Zapret Mirrly GUI."
                : "Zapret Mirrly GUI installed to C:\\Program Files\\Zapret Mirrly GUI.";
        }

        RefreshPreflightBadges();
        ValidateCurrentPath();
        RefreshButtonsAndStatus();
    }

    private void RefreshPreflightBadges()
    {
        if (_report.IsOsSupported)
            SetBadge(OsBadge, OsBadgeText, $"Win10+ ({_report.OsBuild}) x64", isOk: true);
        else
            SetBadge(OsBadge, OsBadgeText, $"Win {_report.OsMajor}.{_report.OsMinor} ({_report.OsBuild})", isError: true);

        if (_report.HasVcRedistX64)
            SetBadge(VcBadge, VcBadgeText, _ru ? "Установлен" : "Installed", isOk: true);
        else
            SetBadge(VcBadge, VcBadgeText, _ru ? "Будет установлен" : "Will install", isWarn: true);

        if (_report.IsBfeRunning)
            SetBadge(BfeBadge, BfeBadgeText, _ru ? "Активна" : "Running", isOk: true);
        else
            SetBadge(BfeBadge, BfeBadgeText, _ru ? "Не запущена" : "Stopped", isWarn: true);
    }

    private static void SetBadge(Border border, TextBlock label, string text, bool isOk = false, bool isWarn = false, bool isError = false)
    {
        label.Text = text;
        if (isOk)
        {
            border.Background = new SolidColorBrush(Color.FromArgb(0x22, 0x34, 0xD3, 0x99));
            border.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x34, 0xD3, 0x99));
            label.Foreground = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
        }
        else if (isWarn)
        {
            border.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFB, 0xBF, 0x24));
            border.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFB, 0xBF, 0x24));
            label.Foreground = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
        }
        else if (isError)
        {
            border.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xF8, 0x71, 0x71));
            border.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xF8, 0x71, 0x71));
            label.Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
        }
    }

    private bool ValidateCurrentPath()
    {
        var (ok, err, warn) = SystemChecks.ValidateInstallPath(InstallPathBox.Text, _ru);
        if (!ok && err != null)
        {
            PathValidationText.Text = err;
            PathValidationText.Foreground = (Brush)Application.Current.Resources["DangerBrush"];
            PathValidationText.Visibility = Visibility.Visible;
            return false;
        }
        if (!string.IsNullOrEmpty(warn))
        {
            PathValidationText.Text = warn;
            PathValidationText.Foreground = (Brush)Application.Current.Resources["WarningBrush"];
            PathValidationText.Visibility = Visibility.Visible;
            return true;
        }

        PathValidationText.Visibility = Visibility.Collapsed;
        return true;
    }

    private void RefreshButtonsAndStatus()
    {
        switch (_mode)
        {
            case ScreenMode.Welcome:
                SecondaryFooterButton.Visibility = Visibility.Visible;
                SecondaryFooterButtonText.Text = _ru ? "Отмена" : "Cancel";
                PrimaryFooterButton.Visibility = Visibility.Visible;
                PrimaryFooterButtonText.Text = _ru ? "Установить" : "Install";
                PrimaryFooterButton.Style = (Style)Application.Current.Resources["BrassPrimaryButtonStyle"];
                PrimaryFooterButton.IsEnabled = ValidateCurrentPath();
                AutomationProperties.SetName(SecondaryFooterButton, SecondaryFooterButtonText.Text);
                AutomationProperties.SetName(PrimaryFooterButton, PrimaryFooterButtonText.Text);
                break;

            case ScreenMode.Unsupported:
                SecondaryFooterButton.Visibility = Visibility.Collapsed;
                PrimaryFooterButton.Visibility = Visibility.Visible;
                PrimaryFooterButtonText.Text = _ru ? "Закрыть" : "Close";
                PrimaryFooterButton.Style = (Style)Application.Current.Resources["SecondaryButtonStyle"];
                PrimaryFooterButton.IsEnabled = true;
                AutomationProperties.SetName(PrimaryFooterButton, PrimaryFooterButtonText.Text);
                break;

            case ScreenMode.Progress:
                SecondaryFooterButton.Visibility = Visibility.Visible;
                SecondaryFooterButtonText.Text = _ru ? "Отмена" : "Cancel";
                PrimaryFooterButton.Visibility = Visibility.Collapsed;
                AutomationProperties.SetName(SecondaryFooterButton, SecondaryFooterButtonText.Text);
                break;

            case ScreenMode.Done:
                SecondaryFooterButton.Visibility = Visibility.Collapsed;
                PrimaryFooterButton.Visibility = Visibility.Visible;
                PrimaryFooterButtonText.Text = _ru ? "Готово" : "Finish";
                PrimaryFooterButton.Style = (Style)Application.Current.Resources["BrassPrimaryButtonStyle"];
                PrimaryFooterButton.IsEnabled = true;
                LaunchAfterFinishCheck.Visibility = _installSucceeded && !_uninstalledDone ? Visibility.Visible : Visibility.Collapsed;
                AutomationProperties.SetName(PrimaryFooterButton, PrimaryFooterButtonText.Text);
                break;

            case ScreenMode.Uninstall:
                SecondaryFooterButton.Visibility = Visibility.Visible;
                SecondaryFooterButtonText.Text = _ru ? "Отмена" : "Cancel";
                PrimaryFooterButton.Visibility = Visibility.Visible;
                PrimaryFooterButtonText.Text = _ru ? "Удалить" : "Uninstall";
                PrimaryFooterButton.Style = (Style)Application.Current.Resources["DangerButtonStyle"];
                PrimaryFooterButton.IsEnabled = _isPreview ||
                    (!string.IsNullOrWhiteSpace(_uninstallTargetDir) &&
                     SystemChecks.ValidateInstallPath(_uninstallTargetDir!, _ru).IsValid &&
                     Directory.Exists(_uninstallTargetDir));
                AutomationProperties.SetName(SecondaryFooterButton, SecondaryFooterButtonText.Text);
                AutomationProperties.SetName(PrimaryFooterButton, PrimaryFooterButtonText.Text);
                break;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (_mode == ScreenMode.Progress)
        {
            if (SecondaryFooterButton.IsEnabled)
                _cts?.Cancel();
            return;
        }
        Close();
    }

    private void LangSwitchButton_Click(object sender, RoutedEventArgs e)
    {
        _ru = !_ru;
        ApplyLocalization();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        Close();
    }

    private void InstallPathBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_mode == ScreenMode.Welcome)
            RefreshButtonsAndStatus();
    }

    private void BrowsePathButton_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = _ru ? "Выберите папку установки Zapret Mirrly GUI" : "Select Zapret Mirrly GUI installation folder",
            SelectedPath = Directory.Exists(InstallPathBox.Text) ? InstallPathBox.Text : InstallEngine.GetDefaultInstallDirectory()
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            string chosen = dlg.SelectedPath.TrimEnd('\\', '/');
            string leaf = Path.GetFileName(chosen);
            if (!leaf.Equals("Zapret Mirrly GUI", StringComparison.OrdinalIgnoreCase) &&
                !leaf.Equals("ZapretMirrlyGUI", StringComparison.OrdinalIgnoreCase))
            {
                chosen = Path.Combine(chosen, "Zapret Mirrly GUI");
            }
            InstallPathBox.Text = chosen;
        }
    }

    private void SecondaryFooterButton_Click(object sender, RoutedEventArgs e)
    {
        if (_mode == ScreenMode.Progress)
        {
            _cts?.Cancel();
            return;
        }
        Close();
    }

    private async void PrimaryFooterButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isPreview)
        {
            Close();
            return;
        }

        if (_mode == ScreenMode.Unsupported)
        {
            Close();
            return;
        }

        if (_mode == ScreenMode.Done)
        {
            if (_installSucceeded && !_uninstalledDone && LaunchAfterFinishCheck.IsChecked == true)
            {
                string targetExe = Path.Combine(InstallPathBox.Text.Trim(), InstallEngine.AppExeName);
                if (File.Exists(targetExe))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = targetExe,
                            WorkingDirectory = Path.GetDirectoryName(targetExe) ?? "",
                            UseShellExecute = true
                        });
                    }
                    catch { }
                }
            }
            Close();
            return;
        }

        if (_mode == ScreenMode.Welcome)
        {
            if (!ValidateCurrentPath()) return;

            SwitchMode(ScreenMode.Progress);
            ProgressTitleText.Text = _ru ? "Установка Zapret Mirrly GUI..." : "Installing Zapret Mirrly GUI...";
            _cts = new CancellationTokenSource();

            var progress = new Progress<(string Status, double Progress)>(p =>
            {
                bool changed = ProgressStatusText.Text != p.Status;
                ProgressStatusText.Text = p.Status;
                InstallProgressBar.Value = p.Progress;
                ProgressPercentText.Text = $"{p.Progress:0}%";
                if (changed)
                    RaiseLiveRegionChanged(ProgressStatusText);
            });

            var (ok, msg) = await InstallEngine.InstallAsync(
                InstallPathBox.Text,
                installVcRedistIfMissing: InstallVcCheck.IsChecked == true,
                createDesktopShortcut: DesktopShortcutCheck.IsChecked == true,
                createStartMenuShortcut: StartMenuShortcutCheck.IsChecked == true,
                runAtStartup: RunAtStartupCheck.IsChecked == true,
                ru: _ru,
                progress,
                _cts.Token);

            _installSucceeded = ok;
            _uninstalledDone = false;
            DoneTitleText.Text = ok
                ? (_ru ? "Установка завершена" : "Installation completed")
                : (_ru ? "Ошибка установки" : "Installation failed");
            DoneTitleText.Foreground = (Brush)Application.Current.Resources[ok ? "SuccessBrush" : "DangerBrush"];
            DoneBodyText.Text = ok
                ? (msg + "\n" + InstallPathBox.Text.Trim())
                : msg;
            SwitchMode(ScreenMode.Done);
            return;
        }

        if (_mode == ScreenMode.Uninstall)
        {
            SwitchMode(ScreenMode.Progress);
            ProgressTitleText.Text = _ru ? "Удаление Zapret Mirrly GUI..." : "Uninstalling Zapret Mirrly GUI...";
            SecondaryFooterButton.IsEnabled = false;

            var progress = new Progress<(string Status, double Progress)>(p =>
            {
                bool changed = ProgressStatusText.Text != p.Status;
                ProgressStatusText.Text = p.Status;
                InstallProgressBar.Value = p.Progress;
                ProgressPercentText.Text = $"{p.Progress:0}%";
                if (changed)
                    RaiseLiveRegionChanged(ProgressStatusText);
            });

            var (ok, msg) = await InstallEngine.UninstallAsync(
                _uninstallTargetDir ?? "",
                removeUserData: RemoveUserDataCheck.IsChecked == true,
                ru: _ru,
                progress);

            _installSucceeded = ok;
            _uninstalledDone = true;
            DoneTitleText.Text = ok
                ? (_ru ? "Удаление завершено" : "Uninstallation completed")
                : (_ru ? "Ошибка удаления" : "Uninstallation failed");
            DoneTitleText.Foreground = (Brush)Application.Current.Resources[ok ? "SuccessBrush" : "DangerBrush"];
            DoneBodyText.Text = msg;
            SwitchMode(ScreenMode.Done);
        }
    }
}
