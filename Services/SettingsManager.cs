using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;

namespace ZapretMirrlyGUI.Services;

public class AppSettings
{
    public string LastSelectedPreset { get; set; } = "general.bat";
    public string DiagnosticsTestType { get; set; } = "standard";
    public string DiagnosticsRunMode { get; set; } = "all";
    public string DiagnosticsTimeout { get; set; } = "5";
    public string DiagnosticsCustomDpiHost { get; set; } = "";
    public List<string> DiagnosticsSelectedPresets { get; set; } = new();
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool MinimizeToTrayOnMinimize { get; set; } = true;
    public bool AskBeforeClosing { get; set; } = false;
    public bool MonochromeTrayIcon { get; set; } = false;

    // mirrlyengine Telegram Proxy settings
    public bool TgWsProxyEnabled { get; set; } = false;
    public bool TgWsProxyAutoStart { get; set; } = true;
    public string ProxyMode { get; set; } = "MTPROTO"; // MTPROTO | SOCKS5
    public int TgWsProxyPort { get; set; } = 1443;
    public int Socks5ProxyPort { get; set; } = 10808;
    public string TgWsProxyHost { get; set; } = "127.0.0.1";
    public string TgWsProxySecret { get; set; } = "2924fc12c2c0e18a00cd7ddf5a5e5db6";
    public int AutoPilotMode { get; set; } = 1; // 0 = OFF, 1 = FULL_AUTO, 2 = EMERGENCY_RESCUE
    public bool TgWsProxyCfProxy { get; set; } = true;
    public string TgWsProxyWorkerDomains { get; set; } = "";
    public string ProxyDohMode { get; set; } = "auto"; // auto | system_only | yandex | adguard | cloudflare_clean | comss
    public string ProxySpeedPreset { get; set; } = "TURBO"; // ECO | BALANCED | TURBO | ULTRA
    public int ProxySocks5UplinkMode { get; set; } = 1; // 0 = Worker, 1 = Flowseal CDN
    public bool ProxySocks5Optimistic { get; set; } = true;
    public string ProxySocks5Username { get; set; } = "";
    public string ProxySocks5Password { get; set; } = "";
    public bool ProxyTlsEnabled { get; set; } = false;
    public string ProxyTlsFingerprint { get; set; } = "chrome"; // chrome | firefox | safari | ios | randomized
    public bool ProxyTlsClientHelloSplit { get; set; } = true;
    public bool ProxyTlsSplitAllDomains { get; set; } = true;
    public string ProxyTlsSplitMode { get; set; } = "sni_mid"; // sni_mid | byte_2 | byte_5 | multisplit
    public int ProxyTlsSplitDelayMs { get; set; } = 0;
    public bool ProxyTlsRecordFragment { get; set; } = false;
    public bool ProxyTlsRecordPadding { get; set; } = true;
    public bool ProxyWsHttpFallback { get; set; } = true;
    public int ProxyMediaGatewayMode { get; set; } = 0; // 0 = Default, 1 = Flowseal 220, 2 = Passthrough
    public bool ProxySocks5SafeMediaHandshake { get; set; } = true;
    public bool ProxyMediaCdnStripe { get; set; } = true;
    public bool ProxyFlowsealPerDc { get; set; } = true;
    public bool ProxyTcpNoDelay { get; set; } = true;

    // GUI update settings
    public bool AutoCheckGuiUpdates { get; set; } = true;
    public string SkippedGuiVersion { get; set; } = "";
    public DateTime SkippedGuiVersionTime { get; set; } = DateTime.MinValue;

    // Custom launch parameters
    public string CustomWinwsArgs { get; set; } = "";

    // Traffic Filter settings
    public bool AutoHostlist { get; set; } = false;
    public string BindInterface { get; set; } = "default";
    public string IpProtocolMode { get; set; } = "ipv4";
    public string GameFilterCustomTcpPorts { get; set; } = "";
    public string GameFilterCustomUdpPorts { get; set; } = "";

    // Folders & Files settings
    public bool UseAutoPaths { get; set; } = true;
    public string CustomZapretRoot { get; set; } = "";
    public string CustomListsPath { get; set; } = "";
    public string CustomBackupPath { get; set; } = "";

    // Databases & lists auto update settings
    public bool AutoUpdateDatabase { get; set; } = false;

    // Window Backdrops
    public string AppBackdropType { get; set; } = "Mica"; // Mica, Acrylic, None
    public string TrayBackdropType { get; set; } = "Acrylic"; // Mica, Acrylic, None

    // Themes & Localization
    public string AppTheme { get; set; } = "Dark"; // Dark, Light, Amoled (Standard treated as Dark)
    public string AppLanguage { get; set; } = "auto"; // auto | ru | en

    // Global HotKeys
    public bool HotKeysEnabled { get; set; } = true;
    public string HotKeyToggleDpi { get; set; } = "Ctrl+Alt+Z";
    public string HotKeyToggleTg { get; set; } = "Ctrl+Alt+X";
    public string HotKeyToggleAll { get; set; } = "Ctrl+Alt+C";

    // Version tracking
    public string LastSeenVersion { get; set; } = "";
    public string PendingListsMigrationFromVersion { get; set; } = "";
    public string PendingListsMigrationToVersion { get; set; } = "";
}

public static class SettingsManager
{
    private static readonly string FolderPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ZapretMirrlyGUI"
    );
    private static readonly string FilePath = Path.Combine(FolderPath, "settings.json");

    private static AppSettings _settings = new();

    static SettingsManager()
    {
        Load();
    }

    public static AppSettings Instance => _settings;

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded != null)
                {
                    _settings = loaded;
                }
            }
        }
        catch { }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(FolderPath);
            var json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FilePath, json);
        }
        catch { }
    }
}
