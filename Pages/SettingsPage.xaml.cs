using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;
using Windows.UI.Core;
using ZapretMirrlyGUI.Services;

namespace ZapretMirrlyGUI.Pages;

public sealed partial class SettingsPage : Page
{
    private string _savedAppBackdropType = "Mica";
    private string _savedTrayBackdropType = "Acrylic";
    private string _savedAppTheme = "Dark";
    private string _savedAppLanguage = "auto";
    private bool _savedMonochromeTrayIcon = false;
    private string _draftHotKeyDpi = HotKeyService.DefaultDpiShortcut;
    private string _draftHotKeyTg = HotKeyService.DefaultTgShortcut;
    private string _draftHotKeyAll = HotKeyService.DefaultAllShortcut;
    private string? _recordingHotKeySlot = null;
    private bool _isLoading = false;
    private bool _isFirstLoad = true;
    private string? _downloadedHostsContent = null;

    public SettingsPage()
    {
        InitializeComponent();

        foreach (var item in SettingsNav.MenuItems)
        {
            if (item is NavigationViewItem nvi && nvi.Tag as string == "launch")
            {
                SettingsNav.SelectedItem = nvi;
                LaunchParamsPanel.Visibility = Visibility.Visible;
                break;
            }
        }

        LoadAllSettingsFromDisk();
        LocalizationService.ApplyToTree(this);
        RefreshLocalizedDynamicLabels();
        PreviewKeyDown += SettingsPage_PreviewKeyDown;
        Loaded += SettingsPage_Loaded;
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        CancelHotKeyRecording();
    }

    private void SettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        LocalizationService.ApplyToTree(this);
        RefreshLocalizedDynamicLabels();
        if (_isFirstLoad)
        {
            _isFirstLoad = false;
            AnimationHelper.AnimateElementEntrance(SettingsNav, -12, 0, 0.99, 200, 0);
            AnimationHelper.AnimateElementEntrance(SettingsScrollViewer, 12, 0, 0.985, 200, 30);
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        SettingsManager.Load();
        LoadAllSettingsFromDisk();
        LocalizationService.ApplyToTree(this);
        RefreshLocalizedDynamicLabels();

        var selectedItem = SettingsNav.SelectedItem as NavigationViewItem;
        var tag = selectedItem?.Tag as string ?? "launch";
        UpdatePanelVisibility(tag, animate: false);
    }

    private void LoadAllSettingsFromDisk()
    {
        _isLoading = true;
        try
        {
            var gf = PresetManager.GetGameFilterConfig();
            if (gf.Mode == "all") GameAllRadio.IsChecked = true;
            else if (gf.Mode == "tcp") GameTcpRadio.IsChecked = true;
            else if (gf.Mode == "udp") GameUdpRadio.IsChecked = true;
            else GameDisabledRadio.IsChecked = true;

            GameCustomTcpPortsBox.Text = gf.TcpRange == "1024-65535" ? SettingsManager.Instance.GameFilterCustomTcpPorts : gf.TcpRange;
            GameCustomUdpPortsBox.Text = gf.UdpRange == "1024-65535" ? SettingsManager.Instance.GameFilterCustomUdpPorts : gf.UdpRange;

            var ytWsMode = PresetManager.GetYoutubeWsMode();
            foreach (ComboBoxItem item in YoutubeWsComboBox.Items)
            {
                if (string.Equals(item.Tag as string, ytWsMode, StringComparison.OrdinalIgnoreCase))
                {
                    YoutubeWsComboBox.SelectedItem = item;
                    break;
                }
            }

            LoadActiveFakesSelectors();

            string ipset = PresetManager.GetIpsetStatus();
            if (ipset == "loaded") IpsetLoadedRadio.IsChecked = true;
            else if (ipset == "any") IpsetAnyRadio.IsChecked = true;
            else IpsetNoneRadio.IsChecked = true;

            AutoUpdateToggle.IsOn = LoadUpdateSettings();
            RunAtStartupToggle.IsOn = IsRunAtStartupEnabled();
            MinimizeToTrayOnCloseToggle.IsOn = SettingsManager.Instance.MinimizeToTrayOnClose;
            MinimizeToTrayOnMinimizeToggle.IsOn = SettingsManager.Instance.MinimizeToTrayOnMinimize;
            AutoCheckGuiUpdatesToggle.IsOn = SettingsManager.Instance.AutoCheckGuiUpdates;
            AutoUpdateDatabaseToggle.IsOn = SettingsManager.Instance.AutoUpdateDatabase;

            UpdateServiceStatusInSettings();

            GuiUpdateStatusText.Text = LocalizationService.T(
                $"Установлена: v{AppUpdateService.CurrentGuiVersion}",
                $"Installed: v{AppUpdateService.CurrentGuiVersion}");
            SetBadgeNotChecked(GuiVersionBadge, GuiVersionBadgeText);

            AppUpdateStatusText.Text = LocalizationService.T(
                $"Установлена Flowseal: {ZapretService.GetLocalZapretVersion()}",
                $"Flowseal installed: {ZapretService.GetLocalZapretVersion()}");
            SetBadgeNotChecked(CoreVersionBadge, CoreVersionBadgeText);

            RefreshLocalIpsetAndHostsLabels();

            var interfaces = new List<string> { "default" };
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus == OperationalStatus.Up &&
                        (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                         ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                         ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel))
                    {
                        interfaces.Add(ni.Name);
                    }
                }
            }
            catch { }
            BindInterfaceComboBox.ItemsSource = interfaces;

            var bindInterface = SettingsManager.Instance.BindInterface;
            int bindIdx = interfaces.FindIndex(i => i.Equals(bindInterface, StringComparison.OrdinalIgnoreCase));
            BindInterfaceComboBox.SelectedIndex = bindIdx != -1 ? bindIdx : 0;

            AutoHostlistToggle.IsOn = SettingsManager.Instance.AutoHostlist;

            bool autoPaths = SettingsManager.Instance.UseAutoPaths;
            AutoPathsToggle.IsOn = autoPaths;
            CustomZapretRootTextBox.Text = SettingsManager.Instance.CustomZapretRoot;
            CustomListsPathTextBox.Text = SettingsManager.Instance.CustomListsPath;
            CustomBackupPathTextBox.Text = SettingsManager.Instance.CustomBackupPath;
            BrowseZapretRootBtn.IsEnabled = !autoPaths;
            BrowseListsPathBtn.IsEnabled = !autoPaths;

            _savedAppBackdropType = SettingsManager.Instance.AppBackdropType;
            foreach (ComboBoxItem item in AppBackdropComboBox.Items)
            {
                if (string.Equals(item.Tag as string, _savedAppBackdropType, StringComparison.OrdinalIgnoreCase))
                {
                    AppBackdropComboBox.SelectedItem = item;
                    break;
                }
            }

            _savedTrayBackdropType = SettingsManager.Instance.TrayBackdropType;
            TrayBackdropToggle.IsOn = _savedTrayBackdropType == "Acrylic";

            _savedMonochromeTrayIcon = SettingsManager.Instance.MonochromeTrayIcon;
            MonochromeTrayIconToggle.IsOn = _savedMonochromeTrayIcon;

            _savedAppTheme = SettingsManager.Instance.AppTheme;
            if (string.Equals(_savedAppTheme, "Standard", StringComparison.OrdinalIgnoreCase))
                _savedAppTheme = "Dark";

            foreach (ComboBoxItem item in AppThemeComboBox.Items)
            {
                if (string.Equals(item.Tag as string, _savedAppTheme, StringComparison.OrdinalIgnoreCase))
                {
                    AppThemeComboBox.SelectedItem = item;
                    break;
                }
            }

            _savedAppLanguage = LocalizationService.NormalizeSelection(SettingsManager.Instance.AppLanguage);
            foreach (ComboBoxItem item in AppLanguageComboBox.Items)
            {
                if (string.Equals(item.Tag as string, _savedAppLanguage, StringComparison.OrdinalIgnoreCase))
                {
                    AppLanguageComboBox.SelectedItem = item;
                    break;
                }
            }

            HotKeysEnabledToggle.IsOn = SettingsManager.Instance.HotKeysEnabled;
            _draftHotKeyDpi = SettingsManager.Instance.HotKeyToggleDpi ?? "";
            _draftHotKeyTg = SettingsManager.Instance.HotKeyToggleTg ?? "";
            _draftHotKeyAll = SettingsManager.Instance.HotKeyToggleAll ?? "";
            RefreshHotKeysUiState();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void RefreshLocalizedDynamicLabels()
    {
        bool prevLoading = _isLoading;
        _isLoading = true;
        try
        {
            RefreshLocalIpsetAndHostsLabels();
            UpdateServiceStatusInSettings();
            RefreshHotKeysUiState();
            if (GuiUpdateStatusText != null)
            {
                GuiUpdateStatusText.Text = LocalizationService.T(
                    $"Установлена: v{AppUpdateService.CurrentGuiVersion}",
                    $"Installed: v{AppUpdateService.CurrentGuiVersion}");
            }
            if (AppUpdateStatusText != null)
            {
                AppUpdateStatusText.Text = LocalizationService.T(
                    $"Установлена Flowseal: {ZapretService.GetLocalZapretVersion()}",
                    $"Flowseal installed: {ZapretService.GetLocalZapretVersion()}");
            }
            SetBadgeNotChecked(GuiVersionBadge, GuiVersionBadgeText);
            SetBadgeNotChecked(CoreVersionBadge, CoreVersionBadgeText);

            // Force WinUI 3 ComboBox closed-header display to redraw localized ComboBoxItem strings
            foreach (var cb in new[] { AppLanguageComboBox, AppThemeComboBox, AppBackdropComboBox, YoutubeWsComboBox })
            {
                if (cb != null && cb.SelectedIndex >= 0)
                {
                    int idx = cb.SelectedIndex;
                    cb.SelectedIndex = -1;
                    cb.SelectedIndex = idx;
                }
            }
        }
        finally
        {
            _isLoading = prevLoading;
        }
    }

    private void RefreshLocalIpsetAndHostsLabels()
    {
        var ipsetPath = Path.Combine(ZapretService.FindListsDirectory(), "ipset-all.txt");
        if (File.Exists(ipsetPath))
        {
            var fileInfo = new FileInfo(ipsetPath);
            if (fileInfo.Length > 20)
            {
                IPSetUpdateStatusText.Text = LocalizationService.T(
                    $"Файл ipset-all.txt готов ({fileInfo.Length / 1024.0:F1} КБ)",
                    $"ipset-all.txt is ready ({fileInfo.Length / 1024.0:F1} KB)");
                SetBadgeUpToDate(IpsetVersionBadge, IpsetVersionBadgeText);
            }
            else
            {
                IPSetUpdateStatusText.Text = LocalizationService.T(
                    "Файл ipset-all.txt содержит заглушку",
                    "ipset-all.txt contains a placeholder stub");
                SetBadgeNotChecked(IpsetVersionBadge, IpsetVersionBadgeText);
                IpsetVersionBadgeText.Text = LocalizationService.T("ЗАГЛУШКА", "STUB");
            }
        }
        else
        {
            IPSetUpdateStatusText.Text = LocalizationService.T(
                "Файл ipset-all.txt отсутствует",
                "ipset-all.txt is missing");
            SetBadgeError(IpsetVersionBadge, IpsetVersionBadgeText);
            IpsetVersionBadgeText.Text = LocalizationService.T("ОТСУТСТВУЕТ", "MISSING");
        }

        var hostsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
        if (File.Exists(hostsFile))
        {
            try
            {
                var hostsContent = File.ReadAllText(hostsFile);
                if (hostsContent.Contains("# zapret-discord-youtube start", StringComparison.OrdinalIgnoreCase))
                {
                    HostsUpdateStatusText.Text = LocalizationService.T(
                        "Записи обхода присутствуют в hosts",
                        "Bypass entries are present in hosts");
                    SetBadgeUpToDate(HostsVersionBadge, HostsVersionBadgeText);
                }
                else
                {
                    HostsUpdateStatusText.Text = LocalizationService.T(
                        "Записи обхода отсутствуют",
                        "No bypass entries in hosts");
                    SetBadgeNotChecked(HostsVersionBadge, HostsVersionBadgeText);
                    HostsVersionBadgeText.Text = LocalizationService.T("НЕТ ЗАПИСЕЙ", "NO ENTRIES");
                }
            }
            catch
            {
                HostsUpdateStatusText.Text = LocalizationService.T(
                    "Файл hosts недоступен для чтения",
                    "hosts file could not be read");
                SetBadgeError(HostsVersionBadge, HostsVersionBadgeText);
            }
        }
        else
        {
            HostsUpdateStatusText.Text = LocalizationService.T(
                "Системный файл hosts не найден",
                "System hosts file not found");
            SetBadgeError(HostsVersionBadge, HostsVersionBadgeText);
            HostsVersionBadgeText.Text = LocalizationService.T("НЕ НАЙДЕН", "NOT FOUND");
        }
    }

    private void LoadActiveFakesSelectors()
    {
        var info = PresetManager.GetActiveFakesInfo();
        DiscordFakeComboBox.ItemsSource = info.AvailableFakes;
        GameFakeComboBox.ItemsSource = info.AvailableFakes;
        DiscordFakeComboBox.SelectedItem = info.AvailableFakes.Contains(info.CurrentDiscordFake) ? info.CurrentDiscordFake : null;
        GameFakeComboBox.SelectedItem = info.AvailableFakes.Contains(info.CurrentGameFake) ? info.CurrentGameFake : null;
    }

    private void ApplyFakesBtn_Click(object sender, RoutedEventArgs e)
    {
        bool ok1 = true, ok2 = true;
        if (DiscordFakeComboBox.SelectedItem is string dFake)
            ok1 = PresetManager.ReplaceActiveFake(isDiscordUdp: true, dFake);
        if (GameFakeComboBox.SelectedItem is string gFake)
            ok2 = PresetManager.ReplaceActiveFake(isDiscordUdp: false, gFake);

        AnimationHelper.ShowInlineBannerAsync(
            SettingsInlineBanner,
            SettingsInlineLabel,
            (ok1 && ok2)
                ? LocalizationService.T("Активные UDP-фейки обновлены", "Active UDP fakes updated")
                : LocalizationService.T("Ошибка замены UDP-фейков", "Failed to replace UDP fakes"),
            isError: !(ok1 && ok2));
    }

    private static bool LoadUpdateSettings()
    {
        var root = ZapretService.FindZapretRoot();
        return File.Exists(Path.Combine(root, "utils", "check_updates.enabled"));
    }

    private static bool IsRunAtStartupEnabled()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            return key?.GetValue("ZapretMirrlyGUI") != null;
        }
        catch { return false; }
    }

    private static void SetRunAtStartupInRegistry(bool enable)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key == null) return;
            if (enable)
            {
                var path = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(path))
                    key.SetValue("ZapretMirrlyGUI", $"\"{path}\"");
            }
            else
            {
                key.DeleteValue("ZapretMirrlyGUI", false);
            }
        }
        catch { }
    }

    private void SettingsNav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var tag = (args.SelectedItem as NavigationViewItem)?.Tag as string
               ?? (sender.SelectedItem as NavigationViewItem)?.Tag as string
               ?? (args.SelectedItemContainer?.Tag as string);

        if (tag != null)
            UpdatePanelVisibility(tag, animate: !_isLoading);
    }

    private void UpdatePanelVisibility(string tag, bool animate)
    {
        LaunchParamsPanel.Visibility = string.Equals(tag, "launch", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        FiltersPanel.Visibility = string.Equals(tag, "filters", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        FilesFoldersPanel.Visibility = string.Equals(tag, "folders", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        UpdatesPanel.Visibility = string.Equals(tag, "updates", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;

        if (animate)
        {
            UIElement active = tag.ToLowerInvariant() switch
            {
                "filters" => FiltersPanel,
                "folders" => FilesFoldersPanel,
                "updates" => UpdatesPanel,
                _ => LaunchParamsPanel
            };
            AnimationHelper.AnimatePanelSwitch(active);
        }
    }

    private void OpenRootFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var root = ZapretService.FindZapretRoot();
        if (Directory.Exists(root))
            Process.Start("explorer.exe", $"\"{root}\"");
    }

    private void OpenListsFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var listsDir = ZapretService.FindListsDirectory();
        if (Directory.Exists(listsDir))
            Process.Start("explorer.exe", $"\"{listsDir}\"");
    }

    private void AutoPathsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        bool auto = AutoPathsToggle.IsOn;
        BrowseZapretRootBtn.IsEnabled = !auto;
        BrowseListsPathBtn.IsEnabled = !auto;
        if (auto)
        {
            CustomZapretRootTextBox.Text = "";
            CustomListsPathTextBox.Text = "";
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    public class Win32Window : System.Windows.Forms.IWin32Window
    {
        private readonly IntPtr _hwnd;
        public Win32Window(IntPtr hwnd) => _hwnd = hwnd;
        public IntPtr Handle => _hwnd;
    }

    private static async Task<string?> PickFolderAsync(string title)
    {
        return await Task.Run(() =>
        {
            try
            {
                var hwnd = GetActiveWindow();
                string? selectedPath = null;
                var t = new Thread(() =>
                {
                    using var dialog = new System.Windows.Forms.FolderBrowserDialog
                    {
                        Description = title,
                        UseDescriptionForTitle = true
                    };
                    if (dialog.ShowDialog(hwnd != IntPtr.Zero ? new Win32Window(hwnd) : null) == System.Windows.Forms.DialogResult.OK)
                        selectedPath = dialog.SelectedPath;
                });
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                t.Join();
                return selectedPath;
            }
            catch { return null; }
        });
    }

    private async void BrowseZapretRootBtn_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync(LocalizationService.T("Выберите папку с утилитой zapret", "Select zapret root folder"));
        if (folder != null) CustomZapretRootTextBox.Text = folder;
    }

    private async void BrowseListsPathBtn_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync(LocalizationService.T("Выберите папку со списками доменов", "Select domain lists folder"));
        if (folder != null) CustomListsPathTextBox.Text = folder;
    }

    private async void BrowseBackupPathBtn_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync(LocalizationService.T("Выберите папку для резервных копий", "Select backup folder"));
        if (folder != null) CustomBackupPathTextBox.Text = folder;
    }

    private void ExportBackupBtn_Click(object sender, RoutedEventArgs e)
    {
        var backupDir = CustomBackupPathTextBox.Text.Trim();
        if (string.IsNullOrEmpty(backupDir) || !Directory.Exists(backupDir))
        {
            AnimationHelper.ShowInlineBannerAsync(
                SettingsInlineBanner,
                SettingsInlineLabel,
                LocalizationService.T("Сначала укажите папку для бэкапов", "Select a backup folder first"),
                isError: true);
            return;
        }

        try
        {
            var zipFileName = $"zapret_backup_{DateTime.Now:yyyyMMdd_HHmmss}.zip";
            var targetZipPath = Path.Combine(backupDir, zipFileName);

            var tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(tempDir);

            var listsDir = ZapretService.FindListsDirectory();
            if (Directory.Exists(listsDir))
            {
                var tempLists = Path.Combine(tempDir, "lists");
                Directory.CreateDirectory(tempLists);
                foreach (var f in Directory.GetFiles(listsDir))
                    File.Copy(f, Path.Combine(tempLists, Path.GetFileName(f)), true);
            }

            var localAppData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapretMirrlyGUI");
            var settingsJson = Path.Combine(localAppData, "settings.json");
            if (File.Exists(settingsJson))
                File.Copy(settingsJson, Path.Combine(tempDir, "settings.json"), true);

            var tempZip = Path.GetTempFileName();
            File.Delete(tempZip);
            System.IO.Compression.ZipFile.CreateFromDirectory(tempDir, tempZip);

            if (File.Exists(targetZipPath)) File.Delete(targetZipPath);
            File.Move(tempZip, targetZipPath);
            try { Directory.Delete(tempDir, true); } catch { }

            AnimationHelper.ShowInlineBannerAsync(
                SettingsInlineBanner,
                SettingsInlineLabel,
                LocalizationService.T($"Бэкап создан: {zipFileName}", $"Backup created: {zipFileName}"),
                isError: false);
        }
        catch (Exception ex)
        {
            AnimationHelper.ShowInlineBannerAsync(
                SettingsInlineBanner,
                SettingsInlineLabel,
                LocalizationService.T($"Ошибка бэкапа: {ex.Message}", $"Backup error: {ex.Message}"),
                isError: true);
        }
    }

    private void ImportBackupBtn_Click(object sender, RoutedEventArgs e)
    {
        string? selectedFilePath = null;
        try
        {
            var hwnd = GetActiveWindow();
            var t = new Thread(() =>
            {
                using var dialog = new System.Windows.Forms.OpenFileDialog
                {
                    Title = LocalizationService.T("Выберите файл резервной копии", "Select backup file"),
                    Filter = LocalizationService.T("ZIP-архивы (*.zip)|*.zip|Все файлы (*.*)|*.*", "ZIP archives (*.zip)|*.zip|All files (*.*)|*.*"),
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                };
                if (dialog.ShowDialog(hwnd != IntPtr.Zero ? new Win32Window(hwnd) : null) == System.Windows.Forms.DialogResult.OK)
                    selectedFilePath = dialog.FileName;
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
        }
        catch (Exception ex)
        {
            AnimationHelper.ShowInlineBannerAsync(
                SettingsInlineBanner,
                SettingsInlineLabel,
                LocalizationService.T($"Ошибка выбора: {ex.Message}", $"Selection error: {ex.Message}"),
                isError: true);
            return;
        }

        if (string.IsNullOrEmpty(selectedFilePath)) return;

        try
        {
            var tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(tempDir);
            System.IO.Compression.ZipFile.ExtractToDirectory(selectedFilePath, tempDir);

            var backupSettings = Path.Combine(tempDir, "settings.json");
            var localAppData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapretMirrlyGUI");
            if (File.Exists(backupSettings))
            {
                Directory.CreateDirectory(localAppData);
                File.Copy(backupSettings, Path.Combine(localAppData, "settings.json"), true);
            }

            var backupLists = Path.Combine(tempDir, "lists");
            if (Directory.Exists(backupLists))
            {
                SettingsManager.Load();
                var targetLists = ZapretService.FindListsDirectory();
                Directory.CreateDirectory(targetLists);
                foreach (var f in Directory.GetFiles(backupLists))
                    File.Copy(f, Path.Combine(targetLists, Path.GetFileName(f)), true);
                ListFileHelper.RepairAllListsInDirectory(targetLists);
                _ = Task.Run(() => ZapretService.ApplyListChangesToActiveBypass());
                AssetsExtractor.NotifyListsUpdatedExternally();
            }

            try { Directory.Delete(tempDir, true); } catch { }

            SettingsManager.Load();
            LocalizationService.SetLanguage(SettingsManager.Instance.AppLanguage, notify: false);
            LoadAllSettingsFromDisk();
            if (App.Current is App myApp && myApp.MainWindowInstance != null)
            {
                myApp.MainWindowInstance.ApplyThemeSettings();
                myApp.MainWindowInstance.ApplyLanguageSettings();
                myApp.MainWindowInstance.ApplyTrayIconSettings();
            }
            RefreshLocalizedDynamicLabels();

            AnimationHelper.ShowInlineBannerAsync(
                SettingsInlineBanner,
                SettingsInlineLabel,
                LocalizationService.T("Настройки и списки восстановлены", "Settings and lists restored"),
                isError: false);
        }
        catch (Exception ex)
        {
            AnimationHelper.ShowInlineBannerAsync(
                SettingsInlineBanner,
                SettingsInlineLabel,
                LocalizationService.T($"Ошибка восстановления: {ex.Message}", $"Restore error: {ex.Message}"),
                isError: true);
        }
    }

    private async void ReinstallZapretBtn_Click(object sender, RoutedEventArgs e)
    {
        var confirmDialog = new ContentDialog
        {
            Title = LocalizationService.T("Переустановка zapret v2.0.0", "Reinstall zapret v2.0.0"),
            Content = LocalizationService.T(
                "Обход будет временно остановлен, бинарники и драйверы WinDivert распакуются заново. Пользовательские списки сохранятся.\n\nПродолжить?",
                "DPI bypass will be stopped temporarily and binaries/WinDivert drivers will be re-extracted. Custom lists will be preserved.\n\nContinue?"),
            PrimaryButtonText = LocalizationService.T("Переустановить", "Reinstall"),
            CloseButtonText = LocalizationService.T("Отмена", "Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = this.XamlRoot
        };

        if (await confirmDialog.ShowAsync() != ContentDialogResult.Primary) return;

        ReinstallZapretBtn.IsEnabled = false;
        if (ReinstallZapretBtn.Content is TextBlock tb) tb.Text = LocalizationService.T("Распаковка...", "Extracting...");

        try
        {
            await Task.Run(() => AssetsExtractor.CleanAndReinstall());
            AnimationHelper.ShowInlineBannerAsync(
                SettingsInlineBanner,
                SettingsInlineLabel,
                LocalizationService.T("Ядро zapret v2.0.0 переустановлено", "zapret v2.0.0 core reinstalled"),
                isError: false);
        }
        catch (Exception ex)
        {
            AnimationHelper.ShowInlineBannerAsync(
                SettingsInlineBanner,
                SettingsInlineLabel,
                LocalizationService.T($"Ошибка: {ex.Message}", $"Error: {ex.Message}"),
                isError: true);
        }
        finally
        {
            ReinstallZapretBtn.IsEnabled = true;
            if (ReinstallZapretBtn.Content is TextBlock tb2) tb2.Text = LocalizationService.T("Переустановить", "Reinstall");
        }
    }

    private void SaveSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var root = ZapretService.FindZapretRoot();

        try
        {
            string gfMode = GameAllRadio.IsChecked == true ? "all"
                : GameTcpRadio.IsChecked == true ? "tcp"
                : GameUdpRadio.IsChecked == true ? "udp"
                : "disabled";

            string rawTcp = GameCustomTcpPortsBox.Text.Trim();
            string rawUdp = GameCustomUdpPortsBox.Text.Trim();

            if (!string.IsNullOrEmpty(rawTcp) && !PresetManager.TryValidatePortRanges(rawTcp, out _))
            {
                AnimationHelper.ShowInlineBannerAsync(
                    SettingsInlineBanner,
                    SettingsInlineLabel,
                    LocalizationService.T("Некорректный TCP-диапазон (пример: 1024-1934,1936-65535)", "Invalid TCP range (e.g. 1024-1934,1936-65535)"),
                    isError: true);
                return;
            }
            if (!string.IsNullOrEmpty(rawUdp) && !PresetManager.TryValidatePortRanges(rawUdp, out _))
            {
                AnimationHelper.ShowInlineBannerAsync(
                    SettingsInlineBanner,
                    SettingsInlineLabel,
                    LocalizationService.T("Некорректный UDP-диапазон (пример: 1024-65535)", "Invalid UDP range (e.g. 1024-65535)"),
                    isError: true);
                return;
            }

            string effectiveTcp = string.IsNullOrEmpty(rawTcp) ? "1024-65535" : rawTcp;
            string effectiveUdp = string.IsNullOrEmpty(rawUdp) ? "1024-65535" : rawUdp;
            PresetManager.SaveGameFilterConfig(new GameFilterConfig(gfMode, effectiveTcp, effectiveUdp));
            SettingsManager.Instance.GameFilterCustomTcpPorts = rawTcp;
            SettingsManager.Instance.GameFilterCustomUdpPorts = rawUdp;

            if (YoutubeWsComboBox.SelectedItem is ComboBoxItem ytItem && ytItem.Tag is string ytMode)
                PresetManager.SaveYoutubeWsMode(ytMode);

            string prevIpsetStatus = PresetManager.GetIpsetStatus();
            bool prevAutoHostlist = SettingsManager.Instance.AutoHostlist;
            bool prevUseAutoPaths = SettingsManager.Instance.UseAutoPaths;
            string prevZapretRoot = SettingsManager.Instance.CustomZapretRoot ?? "";
            string prevListsPath = SettingsManager.Instance.CustomListsPath ?? "";

            string targetIpset = IpsetLoadedRadio.IsChecked == true ? "loaded"
                : IpsetNoneRadio.IsChecked == true ? "none" : "any";
            PresetManager.SetIpsetMode(targetIpset);

            var updateCheckFile = Path.Combine(root, "utils", "check_updates.enabled");
            if (AutoUpdateToggle.IsOn)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(updateCheckFile)!);
                File.WriteAllText(updateCheckFile, "enabled");
            }
            else if (File.Exists(updateCheckFile))
            {
                File.Delete(updateCheckFile);
            }

            SetRunAtStartupInRegistry(RunAtStartupToggle.IsOn);

            SettingsManager.Instance.MinimizeToTrayOnClose = MinimizeToTrayOnCloseToggle.IsOn;
            SettingsManager.Instance.MinimizeToTrayOnMinimize = MinimizeToTrayOnMinimizeToggle.IsOn;
            SettingsManager.Instance.AutoCheckGuiUpdates = AutoCheckGuiUpdatesToggle.IsOn;
            SettingsManager.Instance.AutoUpdateDatabase = AutoUpdateDatabaseToggle.IsOn;

            SettingsManager.Instance.AutoHostlist = AutoHostlistToggle.IsOn;
            SettingsManager.Instance.BindInterface = BindInterfaceComboBox.SelectedItem as string ?? "default";
            SettingsManager.Instance.IpProtocolMode = "both";

            SettingsManager.Instance.UseAutoPaths = AutoPathsToggle.IsOn;
            SettingsManager.Instance.CustomZapretRoot = CustomZapretRootTextBox.Text.Trim();
            SettingsManager.Instance.CustomListsPath = CustomListsPathTextBox.Text.Trim();
            SettingsManager.Instance.CustomBackupPath = CustomBackupPathTextBox.Text.Trim();

            var appBackdrop = (AppBackdropComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Mica";
            var trayBackdrop = TrayBackdropToggle.IsOn ? "Acrylic" : "None";
            var appTheme = (AppThemeComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Dark";
            var appLanguage = LocalizationService.NormalizeSelection((AppLanguageComboBox.SelectedItem as ComboBoxItem)?.Tag as string);
            bool monochromeTrayIcon = MonochromeTrayIconToggle.IsOn;

            SettingsManager.Instance.AppBackdropType = appBackdrop;
            SettingsManager.Instance.TrayBackdropType = trayBackdrop;
            SettingsManager.Instance.AppTheme = appTheme;
            SettingsManager.Instance.AppLanguage = appLanguage;
            SettingsManager.Instance.MonochromeTrayIcon = monochromeTrayIcon;

            CancelHotKeyRecording();
            SettingsManager.Instance.HotKeysEnabled = HotKeysEnabledToggle.IsOn;
            SettingsManager.Instance.HotKeyToggleDpi = _draftHotKeyDpi;
            SettingsManager.Instance.HotKeyToggleTg = _draftHotKeyTg;
            SettingsManager.Instance.HotKeyToggleAll = _draftHotKeyAll;

            _savedAppBackdropType = appBackdrop;
            _savedTrayBackdropType = trayBackdrop;
            _savedAppTheme = appTheme;
            _savedAppLanguage = appLanguage;
            _savedMonochromeTrayIcon = monochromeTrayIcon;

            HotKeyRegistrationResult? hkResult = null;
            LocalizationService.SetLanguage(appLanguage, notify: false);
            if (App.Current is App myApp && myApp.MainWindowInstance != null)
            {
                myApp.MainWindowInstance.ApplyThemeSettings();
                myApp.MainWindowInstance.ApplyLanguageSettings();
                myApp.MainWindowInstance.ApplyTrayIconSettings();
                hkResult = myApp.MainWindowInstance.ApplyHotKeySettings();
            }
            RefreshLocalizedDynamicLabels();

            SettingsManager.Save();

            bool pathsChanged = prevUseAutoPaths != SettingsManager.Instance.UseAutoPaths ||
                                !string.Equals(prevZapretRoot, SettingsManager.Instance.CustomZapretRoot, StringComparison.OrdinalIgnoreCase) ||
                                !string.Equals(prevListsPath, SettingsManager.Instance.CustomListsPath, StringComparison.OrdinalIgnoreCase);
            bool ipsetChanged = !string.Equals(prevIpsetStatus, targetIpset, StringComparison.OrdinalIgnoreCase);
            bool autoHostlistChanged = prevAutoHostlist != SettingsManager.Instance.AutoHostlist;

            if (pathsChanged || ipsetChanged || autoHostlistChanged)
            {
                _ = Task.Run(() => ZapretService.ApplyListChangesToActiveBypass());
                if (pathsChanged || ipsetChanged)
                    AssetsExtractor.NotifyListsUpdatedExternally();
            }
            if (hkResult != null && hkResult.Conflicts.Count > 0)
            {
                AnimationHelper.ShowInlineBannerAsync(
                    SettingsInlineBanner,
                    SettingsInlineLabel,
                    LocalizationService.T(
                        $"Сохранено, но занято в Windows: {string.Join(", ", hkResult.Conflicts)}",
                        $"Saved, but already used in Windows: {string.Join(", ", hkResult.Conflicts)}"),
                    isError: true);
            }
            else
            {
                AnimationHelper.ShowInlineBannerAsync(
                    SettingsInlineBanner,
                    SettingsInlineLabel,
                    LocalizationService.T("Настройки применены и сохранены", "Settings applied and saved"),
                    isError: false);
            }
        }
        catch (Exception ex)
        {
            AnimationHelper.ShowInlineBannerAsync(
                SettingsInlineBanner,
                SettingsInlineLabel,
                LocalizationService.T($"Ошибка: {ex.Message}", $"Error: {ex.Message}"),
                isError: true);
        }
    }

    private void CancelSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        CancelHotKeyRecording();
        SettingsManager.Load();
        SettingsManager.Instance.AppTheme = _savedAppTheme;
        SettingsManager.Instance.AppBackdropType = _savedAppBackdropType;
        SettingsManager.Instance.TrayBackdropType = _savedTrayBackdropType;
        SettingsManager.Instance.AppLanguage = _savedAppLanguage;
        SettingsManager.Instance.MonochromeTrayIcon = _savedMonochromeTrayIcon;

        LocalizationService.SetLanguage(_savedAppLanguage, notify: false);
        if (App.Current is App myApp && myApp.MainWindowInstance != null)
        {
            myApp.MainWindowInstance.ApplyThemeSettings();
            myApp.MainWindowInstance.ApplyLanguageSettings();
            myApp.MainWindowInstance.ApplyTrayIconSettings();
            _ = myApp.MainWindowInstance.ApplyHotKeySettings();
        }

        LoadAllSettingsFromDisk();
        LocalizationService.ApplyToTree(this);
        RefreshLocalizedDynamicLabels();
        AnimationHelper.ShowInlineBannerAsync(
            SettingsInlineBanner,
            SettingsInlineLabel,
            LocalizationService.T("Изменения отменены", "Changes discarded"),
            isError: false);
    }

    private async void CheckAppUpdatesBtn_Click(object sender, RoutedEventArgs e)
    {
        CheckAppUpdatesBtn.IsEnabled = false;
        AppUpdateStatusText.Text = LocalizationService.T("Проверка GitHub...", "Checking GitHub...");
        SetBadgeChecking(CoreVersionBadge, CoreVersionBadgeText);

        var result = await ZapretService.CheckForUpdatesAsync();
        if (result.UpdateAvailable)
        {
            AppUpdateStatusText.Text = LocalizationService.T(
                $"Текущая: {result.CurrentVersion}  •  Доступна: {result.LatestVersion}",
                $"Current: {result.CurrentVersion}  •  Available: {result.LatestVersion}");
            DownloadLatestReleaseBtn.NavigateUri = new Uri(result.DownloadUrl);
            DownloadLatestReleaseBtn.Visibility = Visibility.Visible;
            SetBadgeUpdateAvailable(CoreVersionBadge, CoreVersionBadgeText, result.LatestVersion);
        }
        else
        {
            AppUpdateStatusText.Text = LocalizationService.T(
                $"Установлена: {result.CurrentVersion}  •  Актуально",
                $"Installed: {result.CurrentVersion}  •  Up to date");
            DownloadLatestReleaseBtn.Visibility = Visibility.Collapsed;
            SetBadgeUpToDate(CoreVersionBadge, CoreVersionBadgeText);
        }
        CheckAppUpdatesBtn.IsEnabled = true;
    }

    private async void CheckGuiUpdatesBtn_Click(object sender, RoutedEventArgs e)
    {
        CheckGuiUpdatesBtn.IsEnabled = false;
        GuiUpdateStatusText.Text = LocalizationService.T("Проверка GitHub...", "Checking GitHub...");
        SetBadgeChecking(GuiVersionBadge, GuiVersionBadgeText);

        var result = await AppUpdateService.CheckForGuiUpdatesAsync();
        CheckGuiUpdatesBtn.IsEnabled = true;

        if (result.UpdateAvailable)
        {
            GuiUpdateStatusText.Text = LocalizationService.T(
                $"Текущая: v{AppUpdateService.CurrentGuiVersion}  •  Доступна: {result.LatestVersion}",
                $"Current: v{AppUpdateService.CurrentGuiVersion}  •  Available: {result.LatestVersion}");
            SetBadgeUpdateAvailable(GuiVersionBadge, GuiVersionBadgeText, result.LatestVersion);
        }
        else
        {
            GuiUpdateStatusText.Text = LocalizationService.T(
                $"Установлена: v{AppUpdateService.CurrentGuiVersion}  •  Актуально",
                $"Installed: v{AppUpdateService.CurrentGuiVersion}  •  Up to date");
            SetBadgeUpToDate(GuiVersionBadge, GuiVersionBadgeText);
        }

        var mainWindow = (App.Current as App)?.MainWindowInstance;
        if (mainWindow != null)
        {
            mainWindow.UpdateSidebarStatus(result);
            if (result.UpdateAvailable)
                mainWindow.ShowUpdateModal(result);
        }
    }

    private async void UpdateIPSetListBtn_Click(object sender, RoutedEventArgs e)
    {
        UpdateIPSetListBtn.IsEnabled = false;
        IPSetUpdateStatusText.Text = LocalizationService.T("Загрузка ipset-all.txt...", "Downloading ipset-all.txt...");
        SetBadgeChecking(IpsetVersionBadge, IpsetVersionBadgeText);

        bool success = await ZapretService.UpdateIpsetListAsync();
        if (success)
        {
            var ipsetPath = Path.Combine(ZapretService.FindListsDirectory(), "ipset-all.txt");
            var sizeUnit = LocalizationService.T("КБ", "KB");
            var sizeText = File.Exists(ipsetPath) ? $" ({new FileInfo(ipsetPath).Length / 1024.0:F1} {sizeUnit})" : "";
            IPSetUpdateStatusText.Text = LocalizationService.T(
                $"Обновлено в {DateTime.Now:HH:mm:ss}{sizeText}",
                $"Updated at {DateTime.Now:HH:mm:ss}{sizeText}");
            SetBadgeUpToDate(IpsetVersionBadge, IpsetVersionBadgeText);
        }
        else
        {
            IPSetUpdateStatusText.Text = LocalizationService.T("Не удалось обновить ipset-all.txt", "Failed to update ipset-all.txt");
            SetBadgeError(IpsetVersionBadge, IpsetVersionBadgeText);
        }
        UpdateIPSetListBtn.IsEnabled = true;
    }

    private async void CheckHostsBtn_Click(object sender, RoutedEventArgs e)
    {
        CheckHostsBtn.IsEnabled = false;
        HostsUpdateStatusText.Text = LocalizationService.T("Проверка hosts...", "Checking hosts...");
        SetBadgeChecking(HostsVersionBadge, HostsVersionBadgeText);

        var result = await ZapretService.CheckHostsStatusAsync();
        HostsUpdateStatusText.Text = result.CurrentStatus;
        _downloadedHostsContent = result.DownloadedContent;

        if (result.NeedsUpdate && !string.IsNullOrEmpty(result.DownloadedContent))
        {
            ApplyHostsUpdateBtn.Visibility = Visibility.Visible;
            SetBadgeUpdateAvailable(HostsVersionBadge, HostsVersionBadgeText, "ОБНОВИТЬ");
        }
        else if (result.NeedsUpdate)
        {
            ApplyHostsUpdateBtn.Visibility = Visibility.Collapsed;
            SetBadgeError(HostsVersionBadge, HostsVersionBadgeText);
        }
        else
        {
            ApplyHostsUpdateBtn.Visibility = Visibility.Collapsed;
            SetBadgeUpToDate(HostsVersionBadge, HostsVersionBadgeText);
        }
        CheckHostsBtn.IsEnabled = true;
    }

    private async void ApplyHostsUpdateBtn_Click(object sender, RoutedEventArgs e)
    {
        ApplyHostsUpdateBtn.IsEnabled = false;
        HostsUpdateStatusText.Text = LocalizationService.T("Обновление файла hosts...", "Updating hosts file...");
        SetBadgeChecking(HostsVersionBadge, HostsVersionBadgeText);

        bool success = await ZapretService.ApplyHostsUpdateAsync(_downloadedHostsContent);
        if (success)
        {
            HostsUpdateStatusText.Text = LocalizationService.T(
                $"Файл hosts обновлён ({DateTime.Now:HH:mm:ss})",
                $"hosts file updated ({DateTime.Now:HH:mm:ss})");
            ApplyHostsUpdateBtn.Visibility = Visibility.Collapsed;
            SetBadgeUpToDate(HostsVersionBadge, HostsVersionBadgeText);
        }
        else
        {
            HostsUpdateStatusText.Text = LocalizationService.T(
                "Ошибка проверки SHA-256 или записи hosts",
                "SHA-256 check or hosts write failed");
            ApplyHostsUpdateBtn.IsEnabled = true;
            SetBadgeError(HostsVersionBadge, HostsVersionBadgeText);
        }
    }

    private async void CleanHostsDiscordBtn_Click(object sender, RoutedEventArgs e)
    {
        CleanHostsDiscordBtn.IsEnabled = false;
        HostsUpdateStatusText.Text = LocalizationService.T("Очистка записей Discord/YouTube...", "Clearing Discord/YouTube entries...");
        SetBadgeChecking(HostsVersionBadge, HostsVersionBadgeText);

        var (success, removed) = await ZapretService.CleanHostsDiscordEntriesAsync();
        if (success)
        {
            HostsUpdateStatusText.Text = removed > 0
                ? LocalizationService.T($"Удалено записей: {removed}, кэш DNS сброшен", $"Entries removed: {removed}, DNS cache flushed")
                : LocalizationService.T("Конфликтующих записей не найдено", "No conflicting entries found");
            SetBadgeUpToDate(HostsVersionBadge, HostsVersionBadgeText);
        }
        else
        {
            HostsUpdateStatusText.Text = LocalizationService.T(
                "Ошибка очистки hosts (нужны права Администратора)",
                "Failed to clear hosts (Administrator rights required)");
            SetBadgeError(HostsVersionBadge, HostsVersionBadgeText);
        }
        CleanHostsDiscordBtn.IsEnabled = true;
    }

    private static void SetBadgeChecking(Border badge, TextBlock badgeText)
    {
        badge.Background = ThemeTokens.GetBrush("StatusInfoBgBrush");
        badge.BorderBrush = ThemeTokens.GetBrush("StatusInfoBorderBrush");
        badge.BorderThickness = new Thickness(1);
        badgeText.Text = LocalizationService.T("ПРОВЕРКА", "CHECKING");
        badgeText.Foreground = ThemeTokens.GetBrush("StatusInfoBrush");
    }

    private static void SetBadgeUpToDate(Border badge, TextBlock badgeText)
    {
        badge.Background = ThemeTokens.GetBrush("StatusSuccessBgBrush");
        badge.BorderBrush = ThemeTokens.GetBrush("StatusSuccessBorderBrush");
        badge.BorderThickness = new Thickness(1);
        badgeText.Text = LocalizationService.T("АКТУАЛЬНО", "UP TO DATE");
        badgeText.Foreground = ThemeTokens.GetBrush("StatusSuccessBrush");
    }

    private static void SetBadgeUpdateAvailable(Border badge, TextBlock badgeText, string latestVer)
    {
        badge.Background = ThemeTokens.GetBrush("StatusWarningBgBrush");
        badge.BorderBrush = ThemeTokens.GetBrush("StatusWarningBorderBrush");
        badge.BorderThickness = new Thickness(1);
        badgeText.Text = latestVer == "ОБНОВИТЬ"
            ? LocalizationService.T("ОБНОВИТЬ", "UPDATE")
            : LocalizationService.T($"ДОСТУПНО {latestVer}", $"NEW {latestVer}");
        badgeText.Foreground = ThemeTokens.GetBrush("StatusWarningBrush");
    }

    private static void SetBadgeError(Border badge, TextBlock badgeText)
    {
        badge.Background = ThemeTokens.GetBrush("StatusDangerBgBrush");
        badge.BorderBrush = ThemeTokens.GetBrush("StatusDangerBorderBrush");
        badge.BorderThickness = new Thickness(1);
        badgeText.Text = LocalizationService.T("ОШИБКА", "ERROR");
        badgeText.Foreground = ThemeTokens.GetBrush("StatusDangerBrush");
    }

    private static void SetBadgeNotChecked(Border badge, TextBlock badgeText)
    {
        badge.Background = ThemeTokens.GetBrush("StatusNeutralBgBrush");
        badge.BorderBrush = ThemeTokens.GetBrush("StatusNeutralBorderBrush");
        badge.BorderThickness = new Thickness(1);
        badgeText.Text = LocalizationService.T("ЛОКАЛЬНО", "LOCAL");
        badgeText.Foreground = ThemeTokens.GetBrush("StatusNeutralBrush");
    }

    private void GameRadio_Checked(object sender, RoutedEventArgs e) { }
    private void IpsetRadio_Checked(object sender, RoutedEventArgs e) { }

    private void AppLanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (App.Current is not App myApp || myApp.MainWindowInstance == null) return;

        var tag = LocalizationService.NormalizeSelection((AppLanguageComboBox.SelectedItem as ComboBoxItem)?.Tag as string);
        SettingsManager.Instance.AppLanguage = tag;
        LocalizationService.SetLanguage(tag, notify: false);
        myApp.MainWindowInstance.ApplyLanguageSettings();
        RefreshLocalizedDynamicLabels();
    }

    private void AppBackdropComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        var tag = (AppBackdropComboBox.SelectedItem as ComboBoxItem)?.Tag as string;
        if (tag != null && App.Current is App myApp && myApp.MainWindowInstance != null)
        {
            SettingsManager.Instance.AppBackdropType = tag;
            myApp.MainWindowInstance.ApplyThemeSettings();
        }
    }

    private void TrayBackdropToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        SettingsManager.Instance.TrayBackdropType = TrayBackdropToggle.IsOn ? "Acrylic" : "None";
        if (App.Current is App myApp && myApp.MainWindowInstance != null)
            myApp.MainWindowInstance.ApplyBackdropSettings();
    }

    private void MonochromeTrayIconToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        SettingsManager.Instance.MonochromeTrayIcon = MonochromeTrayIconToggle.IsOn;
        if (App.Current is App myApp && myApp.MainWindowInstance != null)
            myApp.MainWindowInstance.ApplyTrayIconSettings();
    }

    private void AppThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;
        if (App.Current is not App myApp || myApp.MainWindowInstance == null) return;

        var tag = (AppThemeComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Dark";
        SettingsManager.Instance.AppTheme = tag;
        myApp.MainWindowInstance.ApplyThemeSettings();

        // Refresh dynamic code-behind badges to match newly selected theme
        RefreshLocalizedDynamicLabels();
    }

    private void UpdateServiceStatusInSettings()
    {
        bool isInstalled = ZapretService.IsServiceInstalled();
        string status = ZapretService.GetServiceStatus();

        if (SettingsServiceStatusText == null || SettingsToggleServiceButtonText == null || SettingsRemoveServiceButton == null)
            return;

        if (isInstalled)
        {
            SettingsServiceStatusText.Text = LocalizationService.T(
                $"Статус: {ZapretService.FormatServiceStatusRu(status)}",
                $"Status: {ZapretService.FormatServiceStatusRu(status)}");
            SettingsServiceStatusText.Foreground = status == "RUNNING"
                ? ThemeTokens.GetBrush("StatusSuccessBrush")
                : ThemeTokens.GetBrush("StatusWarningBrush");
            SettingsToggleServiceButtonText.Text = status == "RUNNING"
                ? LocalizationService.T("Перезапустить службу", "Restart service")
                : LocalizationService.T("Запустить службу", "Start service");
            SettingsRemoveServiceButton.Visibility = Visibility.Visible;
        }
        else
        {
            SettingsServiceStatusText.Text = LocalizationService.T("Служба не установлена", "Service not installed");
            SettingsServiceStatusText.Foreground = ThemeTokens.GetBrush("TextSecondaryBrush");
            SettingsToggleServiceButtonText.Text = LocalizationService.T("Установить службу", "Install service");
            SettingsRemoveServiceButton.Visibility = Visibility.Collapsed;
        }
    }

    private void SettingsToggleServiceButton_Click(object sender, RoutedEventArgs e)
    {
        string currentPreset = string.IsNullOrEmpty(SettingsManager.Instance.LastSelectedPreset)
            ? "general.bat"
            : SettingsManager.Instance.LastSelectedPreset;

        string gameFilter = PresetManager.GetGameFilterConfig().Mode;
        string resultMsg = ZapretService.InstallService(currentPreset, gameFilter);
        UpdateServiceStatusInSettings();
        if (!ZapretService.IsServiceInstalled() && SettingsServiceStatusText != null)
        {
            SettingsServiceStatusText.Text = resultMsg;
            SettingsServiceStatusText.Foreground = ThemeTokens.GetBrush("StatusDangerBrush");
        }
    }

    private void SettingsRemoveServiceButton_Click(object sender, RoutedEventArgs e)
    {
        ZapretService.RemoveService();
        UpdateServiceStatusInSettings();
    }

    // ── Global HotKeys Recording & Validation ──────────────────────────────

    private void HotKeysEnabledToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        CancelHotKeyRecording();
        RefreshHotKeysUiState();
    }

    private void HotKeyCaptureButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string slot) return;

        if (_recordingHotKeySlot == slot)
        {
            CancelHotKeyRecording();
            return;
        }

        _recordingHotKeySlot = slot;
        HotKeyService.SuspendHotKeys();
        RefreshHotKeysUiState();
        HotKeysStatusHintText.Text = LocalizationService.T(
            "Нажмите новое сочетание клавиш (Esc — отмена, Backspace — очистить).",
            "Press a new key combination (Esc to cancel, Backspace to clear).");
        HotKeysStatusHintText.Foreground = ThemeTokens.GetBrush("BrandAccentBrush");
    }

    private void HotKeyClearButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string slot) return;
        CancelHotKeyRecording();
        SetDraftHotKeySlot(slot, "");
        RefreshHotKeysUiState();
    }

    private void ResetHotKeysButton_Click(object sender, RoutedEventArgs e)
    {
        CancelHotKeyRecording();
        HotKeysEnabledToggle.IsOn = true;
        _draftHotKeyDpi = HotKeyService.DefaultDpiShortcut;
        _draftHotKeyTg = HotKeyService.DefaultTgShortcut;
        _draftHotKeyAll = HotKeyService.DefaultAllShortcut;
        RefreshHotKeysUiState();
        HotKeysStatusHintText.Text = LocalizationService.T(
            "Восстановлены стандартные сочетания. Нажмите «Применить» для сохранения.",
            "Default shortcuts restored. Click \"Apply\" to save.");
        HotKeysStatusHintText.Foreground = ThemeTokens.GetBrush("StatusSuccessBrush");
    }

    private void SettingsPage_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_recordingHotKeySlot == null)
            return;

        e.Handled = true;
        var key = e.Key;

        if (key == VirtualKey.Escape)
        {
            CancelHotKeyRecording();
            return;
        }

        if (key == VirtualKey.Back)
        {
            SetDraftHotKeySlot(_recordingHotKeySlot, "");
            CancelHotKeyRecording();
            return;
        }

        bool ctrl = (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control) & CoreVirtualKeyStates.Down) != 0;
        bool alt = (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu) & CoreVirtualKeyStates.Down) != 0;
        bool shift = (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift) & CoreVirtualKeyStates.Down) != 0;
        bool win = (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.LeftWindows) & CoreVirtualKeyStates.Down) != 0 ||
                   (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.RightWindows) & CoreVirtualKeyStates.Down) != 0;

        if (!HotKeyService.TryFormatFromVirtualKey(ctrl, alt, shift, win, key, out string formatted))
        {
            if (HotKeysStatusHintText != null &&
                key != VirtualKey.Control && key != VirtualKey.LeftControl && key != VirtualKey.RightControl &&
                key != VirtualKey.Menu && key != VirtualKey.LeftMenu && key != VirtualKey.RightMenu &&
                key != VirtualKey.Shift && key != VirtualKey.LeftShift && key != VirtualKey.RightShift &&
                key != VirtualKey.LeftWindows && key != VirtualKey.RightWindows)
            {
                HotKeysStatusHintText.Text = LocalizationService.T(
                    "Добавьте модификатор (Ctrl, Alt, Shift или Win) или выберите клавишу F1-F24.",
                    "Include a modifier (Ctrl, Alt, Shift, or Win) or choose an F1-F24 key.");
                HotKeysStatusHintText.Foreground = ThemeTokens.GetBrush("StatusWarningBrush");
            }
            return;
        }

        if (IsDuplicateHotKeyInOtherSlot(_recordingHotKeySlot, formatted))
        {
            HotKeysStatusHintText.Text = LocalizationService.T(
                $"Сочетание {formatted} уже назначено на другое действие.",
                $"Shortcut {formatted} is already assigned to another action.");
            HotKeysStatusHintText.Foreground = ThemeTokens.GetBrush("StatusWarningBrush");
            return;
        }

        SetDraftHotKeySlot(_recordingHotKeySlot, formatted);
        CancelHotKeyRecording();
    }

    private void CancelHotKeyRecording()
    {
        if (_recordingHotKeySlot != null)
        {
            _recordingHotKeySlot = null;
            HotKeyService.ResumeHotKeys();
            RefreshHotKeysUiState();
        }
    }

    private void SetDraftHotKeySlot(string slot, string value)
    {
        switch (slot)
        {
            case "dpi": _draftHotKeyDpi = value; break;
            case "tg": _draftHotKeyTg = value; break;
            case "all": _draftHotKeyAll = value; break;
        }
    }

    private bool IsDuplicateHotKeyInOtherSlot(string targetSlot, string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate)) return false;
        if (targetSlot != "dpi" && string.Equals(_draftHotKeyDpi, candidate, StringComparison.OrdinalIgnoreCase)) return true;
        if (targetSlot != "tg" && string.Equals(_draftHotKeyTg, candidate, StringComparison.OrdinalIgnoreCase)) return true;
        if (targetSlot != "all" && string.Equals(_draftHotKeyAll, candidate, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private void RefreshHotKeysUiState()
    {
        if (HotKeyDpiButtonText == null || HotKeyTgButtonText == null || HotKeyAllButtonText == null || HotKeysEnabledToggle == null)
            return;

        bool enabled = HotKeysEnabledToggle.IsOn;
        string emptyLabel = LocalizationService.T("Не назначено", "Not assigned");
        string promptLabel = LocalizationService.T("Нажмите клавиши...", "Press keys...");

        void ApplySlot(string slot, Button btn, Button clearBtn, TextBlock textBlock, string value)
        {
            bool recording = _recordingHotKeySlot == slot;
            btn.IsEnabled = enabled;
            clearBtn.IsEnabled = enabled && !string.IsNullOrWhiteSpace(value);
            btn.Opacity = enabled ? 1.0 : 0.45;
            clearBtn.Opacity = clearBtn.IsEnabled ? 1.0 : 0.35;

            if (recording)
            {
                textBlock.Text = promptLabel;
                btn.BorderBrush = ThemeTokens.GetBrush("BrandAccentBrush");
                btn.Background = ThemeTokens.GetBrush("BrandAlphaBackground");
            }
            else
            {
                textBlock.Text = string.IsNullOrWhiteSpace(value) ? emptyLabel : value;
                btn.ClearValue(Control.BorderBrushProperty);
                btn.ClearValue(Control.BackgroundProperty);
            }
        }

        ApplySlot("dpi", HotKeyDpiButton, HotKeyDpiClearBtn, HotKeyDpiButtonText, _draftHotKeyDpi);
        ApplySlot("tg", HotKeyTgButton, HotKeyTgClearBtn, HotKeyTgButtonText, _draftHotKeyTg);
        ApplySlot("all", HotKeyAllButton, HotKeyAllClearBtn, HotKeyAllButtonText, _draftHotKeyAll);

        if (_recordingHotKeySlot == null && HotKeysStatusHintText != null)
        {
            HotKeysStatusHintText.Text = enabled
                ? LocalizationService.T(
                    "Нажмите на поле комбинации и введите новое сочетание, затем нажмите «Применить».",
                    "Click a shortcut box, press the new key combination, then click \"Apply\".")
                : LocalizationService.T(
                    "Глобальные горячие клавиши отключены.",
                    "Global hotkeys are disabled.");
            HotKeysStatusHintText.Foreground = ThemeTokens.GetBrush("TextSecondaryBrush");
        }
    }
}
