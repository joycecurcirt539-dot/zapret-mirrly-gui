using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretMirrlyGUI.Services;

public record MirrlyProxyStats(
    bool Running,
    string Mode,
    string Host,
    int ActivePort,
    ulong TxBytes,
    ulong RxBytes,
    ulong ActiveConns,
    ulong TotalConns,
    ulong BadConns,
    string ActiveEdgeDomain,
    int HealthyDomains,
    int TotalDomains,
    long? MinRttMs,
    int AutoPilotMode,
    bool PlaneNetworkOnline,
    bool PlaneChatsOk,
    bool PlaneMediaOk,
    bool EmergencyRescueApplied,
    string EmergencyRescueReason,
    string CalibrationState,
    string CalibrationPhase,
    int CalibrationProgress,
    string EffectiveDohMode,
    string EffectiveTlsProfile,
    string? LastError);

public static class TgWsProxyService
{
    private const string DefaultDcIps =
        "1:149.154.175.50,2:149.154.167.51,3:149.154.175.100,4:149.154.167.91,5:91.108.56.130,203:91.105.192.100";

    private static readonly Queue<string> _logHistory = new();
    private const int MaxLogHistory = 500;
    private static readonly object _stateLock = new();

    private static bool _engineInitialized;
    private static bool _isRunning;
    private static string _activeMode = "MTPROTO";
    private static string _activeHost = "127.0.0.1";
    private static int _activePort = 1443;
    private static string _activeSecret = "";
    private static long _networkGeneration = 1;
    private static string? _lastError;

    // Pinned delegate to prevent GC collection while native code holds the function pointer.
    private static readonly MirrlyEngineNative.LogCallback _nativeLogCallback = OnNativeLog;

    public static event Action<string>? OnLogReceived;
    public static event Action<bool>? OnStatusChanged;

    public static bool IsRunning
    {
        get
        {
            lock (_stateLock)
            {
                return _isRunning;
            }
        }
    }

    public static string ActiveMode
    {
        get
        {
            lock (_stateLock)
            {
                return _activeMode;
            }
        }
    }

    public static int ActivePort
    {
        get
        {
            lock (_stateLock)
            {
                return _activePort;
            }
        }
    }

    public static string ActiveHost
    {
        get
        {
            lock (_stateLock)
            {
                return _activeHost;
            }
        }
    }

    public static string? LastError
    {
        get
        {
            lock (_stateLock)
            {
                return _lastError;
            }
        }
    }

    private static void EnsureEngineInitialized()
    {
        lock (_stateLock)
        {
            if (_engineInitialized) return;
            _engineInitialized = true;

            MirrlyEngineNative.EnsureResolverRegistered();
            MirrlyEngineNative.SetLogCallback(_nativeLogCallback, IntPtr.Zero);

            var cacheDir = Path.Combine(AssetsExtractor.GetAppDataRoot(), "mirrly_cache");
            Directory.CreateDirectory(cacheDir);
            MirrlyEngineNative.SetCfProxyCacheDir(cacheDir);
            MirrlyEngineNative.SetMaxSocketBufferCeiling(4 * 1024 * 1024);
        }
    }

    private static void OnNativeLog(int level, IntPtr messagePtr, IntPtr userData)
    {
        if (messagePtr == IntPtr.Zero) return;
        var msg = Marshal.PtrToStringUTF8(messagePtr);
        if (string.IsNullOrWhiteSpace(msg)) return;

        var prefix = level switch
        {
            MirrlyEngineNative.MIRRLY_LOG_WARN => "[WARN]",
            MirrlyEngineNative.MIRRLY_LOG_ERROR => "[ERROR]",
            MirrlyEngineNative.MIRRLY_LOG_DEBUG => "[DEBUG]",
            _ => "[ENGINE]"
        };
        Log($"{prefix} {msg.Trim()}");
    }

    public static void ApplySettingsToEngine()
    {
        EnsureEngineInitialized();
        var s = SettingsManager.Instance;

        long gen = Interlocked.Increment(ref _networkGeneration);
        var profileJson = JsonSerializer.Serialize(new
        {
            schema_version = 1,
            generation = gen,
            validated = true,
            suspended = false,
            metered = false,
            roaming = false,
            congested = false,
            transport = "ETHERNET",
            cellular = false,
            wifi = true,
            screen_on = true,
            power_save_mode = false,
            power_mode = "ACTIVE"
        });
        MirrlyEngineNative.SetNetworkProfileJson(profileJson);
        MirrlyEngineNative.SetNetworkProfile(0);
        MirrlyEngineNative.SetScreenState(1, 0);

        // Single-Authority: push AutoPilot mode before listeners start / live updates.
        MirrlyEngineNative.SetAutoPilotMode(Math.Clamp(s.AutoPilotMode, 0, 2));

        // CF Worker domain (take first entry if user specified comma-separated list)
        string cfDomain = (s.TgWsProxyWorkerDomains ?? "")
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault()?.Trim() ?? "";
        MirrlyEngineNative.SetCfProxyConfig(s.TgWsProxyCfProxy ? 1 : 0, cfDomain);

        // DoH mode
        MirrlyEngineNative.SetDohMode(string.IsNullOrWhiteSpace(s.ProxyDohMode) ? "auto" : s.ProxyDohMode.Trim());

        // Speed preset -> pool & socket buffers
        (int standby, int bufBytes) = (s.ProxySpeedPreset ?? "TURBO").ToUpperInvariant() switch
        {
            "ECO" => (1, 131_072),
            "BALANCED" => (2, 262_144),
            "ULTRA" => (4, 1_048_576),
            _ => (3, 524_288)
        };
        MirrlyEngineNative.SetMtprotoStandbyPerActiveSlot(standby);
        MirrlyEngineNative.SetPoolSize(standby);
        MirrlyEngineNative.SetSocketBufferSizes(bufBytes, bufBytes);
        MirrlyEngineNative.SetTcpNoDelay(s.ProxyTcpNoDelay ? 1 : 0);

        // TLS / DPI evasion
        MirrlyEngineNative.SetTlsEnabled(s.ProxyTlsEnabled ? 1 : 0);
        MirrlyEngineNative.SetTlsRecordPaddingEnabled(s.ProxyTlsRecordPadding ? 1 : 0);
        MirrlyEngineNative.SetTlsClientHelloSplitEnabled(s.ProxyTlsClientHelloSplit ? 1 : 0);
        MirrlyEngineNative.SetTlsSplitAllDomainsEnabled(s.ProxyTlsSplitAllDomains ? 1 : 0);
        MirrlyEngineNative.SetTlsSplitOptions(
            string.IsNullOrWhiteSpace(s.ProxyTlsSplitMode) ? "sni_mid" : s.ProxyTlsSplitMode.Trim(),
            Math.Clamp(s.ProxyTlsSplitDelayMs, 0, 100),
            s.ProxyTlsRecordFragment ? 1 : 0);
        MirrlyEngineNative.SetTlsFingerprintProfile(
            string.IsNullOrWhiteSpace(s.ProxyTlsFingerprint) ? "chrome" : s.ProxyTlsFingerprint.Trim());
        MirrlyEngineNative.SetWsHttpFallbackEnabled(s.ProxyWsHttpFallback ? 1 : 0);

        // Media rescue & Flowseal per-DC
        MirrlyEngineNative.SetFlowsealPerDcEnabled(s.ProxyFlowsealPerDc ? 1 : 0);
        MirrlyEngineNative.SetMediaGatewayMode(Math.Clamp(s.ProxyMediaGatewayMode, 0, 2));
        MirrlyEngineNative.SetSocks5SafeMediaHandshakeEnabled(s.ProxySocks5SafeMediaHandshake ? 1 : 0);
        MirrlyEngineNative.SetMediaCdnStripeEnabled(s.ProxyMediaCdnStripe ? 1 : 0);

        // SOCKS5 options
        MirrlyEngineNative.SetSocks5Optimistic(s.ProxySocks5Optimistic ? 1 : 0);
        MirrlyEngineNative.SetSocks5UplinkMode(s.ProxySocks5UplinkMode == 0 ? 0 : 1);
        MirrlyEngineNative.SetSocks5Auth(s.ProxySocks5Username ?? "", s.ProxySocks5Password ?? "");

        // MTProto secret validation
        string cleanSecret = NormalizeSecret(s.TgWsProxySecret);
        if (!string.IsNullOrEmpty(cleanSecret))
        {
            MirrlyEngineNative.SetSecret(cleanSecret);
        }
    }

    public static Task StartProxyAsync() => Task.Run(StartProxy);

    public static void StartProxy()
    {
        if (IsRunning) StopProxy();

        try
        {
            EnsureEngineInitialized();
            ApplySettingsToEngine();

            var s = SettingsManager.Instance;
            string host = string.IsNullOrWhiteSpace(s.TgWsProxyHost) ? "127.0.0.1" : s.TgWsProxyHost.Trim();
            string mode = string.Equals(s.ProxyMode, "SOCKS5", StringComparison.OrdinalIgnoreCase) ? "SOCKS5" : "MTPROTO";

            int requestedPort = mode == "SOCKS5" ? s.Socks5ProxyPort : s.TgWsProxyPort;
            if (requestedPort <= 0 || requestedPort > 65535)
                requestedPort = mode == "SOCKS5" ? 10808 : 1443;

            Log($"[PROXY] Запуск mirrlyengine ({mode}) на {host}:{requestedPort} (AutoPilot={s.AutoPilotMode})...");

            int rc;
            int boundPort;
            if (mode == "SOCKS5")
            {
                rc = MirrlyEngineNative.StartSocks5Proxy(host, requestedPort, 0);
                boundPort = MirrlyEngineNative.GetSocks5ListenPort();
            }
            else
            {
                string secret = NormalizeSecret(s.TgWsProxySecret);
                if (string.IsNullOrEmpty(secret))
                {
                    secret = "2924fc12c2c0e18a00cd7ddf5a5e5db6";
                    s.TgWsProxySecret = secret;
                }
                rc = MirrlyEngineNative.StartProxy(host, requestedPort, DefaultDcIps, secret, 0);
                boundPort = MirrlyEngineNative.GetMtprotoListenPort();
            }

            if (rc != MirrlyEngineNative.MIRRLY_START_OK)
            {
                string err = MirrlyEngineNative.ReadAndFreeString(MirrlyEngineNative.GetLastStartError());
                string reason = rc switch
                {
                    MirrlyEngineNative.MIRRLY_START_ERR_ADDR_IN_USE => $"Порт {requestedPort} уже занят другим процессом.",
                    MirrlyEngineNative.MIRRLY_START_ERR_PERMISSION_DENIED => $"Нет прав на открытие порта {requestedPort}.",
                    _ => string.IsNullOrWhiteSpace(err) ? $"Код ошибки движка: {rc}" : err
                };

                lock (_stateLock)
                {
                    _isRunning = false;
                    _lastError = reason;
                }
                Log($"[PROXY ERROR] Не удалось запустить {mode}: {reason}");
                OnStatusChanged?.Invoke(false);
                return;
            }

            if (boundPort <= 0) boundPort = requestedPort;

            lock (_stateLock)
            {
                _isRunning = true;
                _activeMode = mode;
                _activeHost = host;
                _activePort = boundPort;
                _activeSecret = mode == "MTPROTO" ? NormalizeSecret(s.TgWsProxySecret) : "";
                _lastError = null;
            }

            s.TgWsProxyEnabled = true;
            SettingsManager.Save();

            if (UnigramLoopbackService.Inspect().NeedsExemption)
            {
                UnigramLoopbackService.EnsureLoopbackExempt(out var uwpMsg);
                Log($"[UWP] {uwpMsg}");
            }

            Log($"[PROXY] mirrlyengine ({mode}) запущен и слушает {host}:{boundPort}.");
            OnStatusChanged?.Invoke(true);
        }
        catch (Exception ex)
        {
            lock (_stateLock)
            {
                _isRunning = false;
                _lastError = ex.Message;
            }
            Log($"[PROXY ERROR] Исключение запуска mirrlyengine: {ex.Message}");
            OnStatusChanged?.Invoke(false);
        }
    }

    public static Task StopProxyAsync() => Task.Run(StopProxy);

    public static void StopProxy()
    {
        SettingsManager.Instance.TgWsProxyEnabled = false;
        SettingsManager.Save();

        bool wasRunning;
        lock (_stateLock)
        {
            wasRunning = _isRunning;
            _isRunning = false;
        }

        if (wasRunning || _engineInitialized)
        {
            try
            {
                MirrlyEngineNative.StopMtprotoProxy();
                MirrlyEngineNative.StopSocks5Proxy();
                MirrlyEngineNative.StopProxy();
                if (wasRunning)
                    Log("[PROXY] mirrlyengine остановлен.");
            }
            catch (Exception ex)
            {
                Log($"[PROXY ERROR] Ошибка остановки mirrlyengine: {ex.Message}");
            }
        }

        OnStatusChanged?.Invoke(false);
    }

    /// <summary>
    /// Applies updated settings to mirrlyengine in-place when only live knobs changed,
    /// or cleanly restarts listeners if protocol mode, host, port, or MTProto secret changed while running.
    /// </summary>
    public static Task ApplySettingsAndRestartIfNeededAsync()
    {
        return Task.Run(() =>
        {
            bool running;
            string prevMode;
            string prevHost;
            int prevPort;
            string prevSecret;

            lock (_stateLock)
            {
                running = _isRunning;
                prevMode = _activeMode;
                prevHost = _activeHost;
                prevPort = _activePort;
                prevSecret = _activeSecret;
            }

            if (!running)
            {
                ApplySettingsToEngine();
                return;
            }

            var s = SettingsManager.Instance;
            string targetMode = string.Equals(s.ProxyMode, "SOCKS5", StringComparison.OrdinalIgnoreCase) ? "SOCKS5" : "MTPROTO";
            string targetHost = string.IsNullOrWhiteSpace(s.TgWsProxyHost) ? "127.0.0.1" : s.TgWsProxyHost.Trim();
            int targetPort = targetMode == "SOCKS5" ? s.Socks5ProxyPort : s.TgWsProxyPort;
            string targetSecret = targetMode == "MTPROTO" ? NormalizeSecret(s.TgWsProxySecret) : "";

            bool listenerChanged =
                !string.Equals(targetMode, prevMode, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(targetHost, prevHost, StringComparison.OrdinalIgnoreCase) ||
                targetPort != prevPort ||
                (targetMode == "MTPROTO" && !string.Equals(targetSecret, prevSecret, StringComparison.OrdinalIgnoreCase));

            if (listenerChanged)
            {
                Log($"[PROXY] Перезапуск слушателя ({prevMode}:{prevPort} -> {targetMode}:{targetPort})...");
                StopProxy();
                StartProxy();
            }
            else
            {
                ApplySettingsToEngine();
                Log("[PROXY] Параметры mirrlyengine обновлены на лету.");
            }
        });
    }

    public static void NotifyNetworkChanged()
    {
        if (!IsRunning) return;
        try
        {
            EnsureEngineInitialized();
            long gen = Interlocked.Increment(ref _networkGeneration);
            MirrlyEngineNative.SetNetworkGeneration(gen);
            var profileJson = JsonSerializer.Serialize(new
            {
                schema_version = 1,
                generation = gen,
                validated = true,
                suspended = false,
                transport = "ETHERNET",
                screen_on = true,
                power_save_mode = false
            });
            MirrlyEngineNative.SetNetworkProfileJson(profileJson);
            MirrlyEngineNative.ResetNetworkSockets();
            Log($"[PROXY] Смена сети (gen={gen}): сокеты mirrlyengine обновлены без остановки.");
        }
        catch (Exception ex)
        {
            Log($"[PROXY WARN] Ошибка обновления сети mirrlyengine: {ex.Message}");
        }
    }

    public static Task<int> StartCalibrationAsync(bool forceRecalibrate)
    {
        return Task.Run(() =>
        {
            EnsureEngineInitialized();
            var mode = string.Equals(ActiveMode, "SOCKS5", StringComparison.OrdinalIgnoreCase) ? "socks5" : "mtproto";
            int rc = MirrlyEngineNative.StartAutoCalibration("windows-desktop", mode, forceRecalibrate ? 1 : 0, 45000);
            Log(rc switch
            {
                1 => "[AUTOPILOT] Применен кэшированный профиль калибровки.",
                0 => "[AUTOPILOT] Запущена калибровка каналов и DPI-профилей...",
                _ => "[AUTOPILOT WARN] Калибровка недоступна (Auto-Pilot отключен)."
            });
            return rc;
        });
    }

    public static void CancelCalibration()
    {
        if (!_engineInitialized) return;
        MirrlyEngineNative.CancelAutoCalibration();
        Log("[AUTOPILOT] Калибровка отменена.");
    }

    public static void ResetCalibrationCache()
    {
        EnsureEngineInitialized();
        MirrlyEngineNative.ResetAutoCalibrationCache();
        Log("[AUTOPILOT] Кэш калибровки очищен.");
    }

    public static (int ProbeMode, string Domain) GetEffectiveTransportProbeTarget()
    {
        var s = SettingsManager.Instance;
        string userDomain = (s.TgWsProxyWorkerDomains ?? "")
            .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault()?.Trim() ?? "";

        bool isSocks5 = string.Equals(
            IsRunning ? ActiveMode : s.ProxyMode,
            "SOCKS5",
            StringComparison.OrdinalIgnoreCase);

        if (isSocks5)
        {
            return (s.ProxySocks5UplinkMode == 0 && !string.IsNullOrWhiteSpace(userDomain))
                ? (2, userDomain)
                : (1, "");
        }

        return (s.TgWsProxyCfProxy && !string.IsNullOrWhiteSpace(userDomain))
            ? (3, userDomain)
            : (0, "");
    }

    public static bool IsLocalListenerReachable(int timeoutMs = 250)
    {
        if (!IsRunning) return false;
        int port = ActivePort;
        if (port <= 0 || port > 65535) return false;

        string rawHost = ActiveHost;
        string host = (rawHost == "0.0.0.0" || string.IsNullOrWhiteSpace(rawHost)) ? "127.0.0.1" : rawHost;

        try
        {
            using var client = new TcpClient();
            var ar = client.BeginConnect(host, port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(Math.Clamp(timeoutMs, 50, 1500)))
                return false;
            client.EndConnect(ar);
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }

    public static Task<string> ProbeHealthAsync()
    {
        return Task.Run(() =>
        {
            EnsureEngineInitialized();
            var (mode, domain) = GetEffectiveTransportProbeTarget();
            string label = string.IsNullOrWhiteSpace(domain) ? "Flowseal CDN" : domain;
            string json = MirrlyEngineNative.ReadAndFreeString(
                MirrlyEngineNative.ProbeTransportHealth(mode, domain, 4000));
            Log($"[PROBE] Результат проверки транспорта ({label}): {json}");
            return json;
        });
    }

    public static MirrlyProxyStats GetStatsSnapshot()
    {
        bool running;
        string mode;
        string host;
        int port;
        string? lastError;

        lock (_stateLock)
        {
            running = _isRunning;
            mode = _activeMode;
            host = _activeHost;
            port = _activePort;
            lastError = _lastError;
        }

        if (!_engineInitialized)
        {
            var s = SettingsManager.Instance;
            return new MirrlyProxyStats(
                running, mode, host, port, 0, 0, 0, 0, 0, "", 0, 0, null,
                s.AutoPilotMode, false, false, false, false, "", "idle", "", 0,
                s.ProxyDohMode, s.ProxyTlsFingerprint, lastError);
        }

        try
        {
            var statsJson = MirrlyEngineNative.ReadAndFreeString(MirrlyEngineNative.GetStatsJson());
            var calJson = MirrlyEngineNative.ReadAndFreeString(MirrlyEngineNative.GetAutoCalibrationStatusJson());
            var balJson = MirrlyEngineNative.ReadAndFreeString(MirrlyEngineNative.GetDomainBalancerStatusJson());
            var engJson = MirrlyEngineNative.ReadAndFreeString(MirrlyEngineNative.GetEngineSettingsJson());
            string dohMode = MirrlyEngineNative.ReadAndFreeString(MirrlyEngineNative.GetDohMode());
            string tlsProf = MirrlyEngineNative.ReadAndFreeString(MirrlyEngineNative.GetTlsFingerprintProfile());
            int autopilotMode = MirrlyEngineNative.GetAutoPilotMode();

            using var statsDoc = SafeParseJson(statsJson);
            using var calDoc = SafeParseJson(calJson);
            using var balDoc = SafeParseJson(balJson);
            using var engDoc = SafeParseJson(engJson);

            var sr = statsDoc?.RootElement;
            var cr = calDoc?.RootElement;
            var br = balDoc?.RootElement;

            ulong tx = GetULongAny(sr, "bytes_up", "tx_bytes");
            ulong rx = GetULongAny(sr, "bytes_down", "rx_bytes");
            ulong activeConns = GetULongAny(sr, "connections_active", "active_conns");
            ulong totalConns = GetULongAny(sr, "connections_total", "total_conns");
            ulong badConns = GetULongAny(sr, "connections_bad", "bad_conns");
            bool netOnline = GetBool(sr, "plane_network_online");
            bool chatsOk = GetBool(sr, "plane_chats_ok");
            bool mediaOk = GetBool(sr, "plane_media_ok");
            bool rescueApplied = GetBool(sr, "emergency_rescue_applied");
            string rescueReason = GetString(sr, "emergency_rescue_reason");

            string activeEdge = GetString(sr, "balancer_active_domain");
            if (string.IsNullOrEmpty(activeEdge))
                activeEdge = GetString(br, "active_domain");

            int healthyDomains = (int)GetULongAny(sr, "balancer_healthy_domains");
            if (healthyDomains == 0)
                healthyDomains = (int)GetULongAny(br, "healthy_count");

            int totalDomains = (int)GetULongAny(sr, "balancer_total_domains");
            if (totalDomains == 0)
                totalDomains = (int)GetULongAny(br, "total_count");

            long? minRtt = TryGetLong(br, "min_rtt_ms") ?? TryGetLong(sr, "min_rtt_ms");
            ExtractBalancerRouteTelemetry(br, ref activeEdge, ref healthyDomains, ref totalDomains, ref minRtt);

            if (string.IsNullOrEmpty(activeEdge))
                activeEdge = ExtractAutoPilotPinnedEdgeDomain(cr);

            string calState = GetString(cr, "state");
            if (string.IsNullOrEmpty(calState)) calState = "idle";
            string calPhase = GetString(cr, "phase");
            int calProgress = (int)GetULong(cr, "progress_percent");

            if (string.IsNullOrEmpty(dohMode))
                dohMode = GetString(engDoc?.RootElement, "doh_mode");
            if (string.IsNullOrEmpty(tlsProf))
                tlsProf = GetString(engDoc?.RootElement, "tls_fingerprint");

            return new MirrlyProxyStats(
                running, mode, host, port, tx, rx, activeConns, totalConns, badConns,
                activeEdge, healthyDomains, totalDomains, minRtt, autopilotMode,
                netOnline, chatsOk, mediaOk, rescueApplied, rescueReason,
                calState, calPhase, calProgress, dohMode, tlsProf, lastError);
        }
        catch
        {
            var s = SettingsManager.Instance;
            return new MirrlyProxyStats(
                running, mode, host, port, 0, 0, 0, 0, 0, "", 0, 0, null,
                s.AutoPilotMode, false, false, false, false, "", "idle", "", 0,
                s.ProxyDohMode, s.ProxyTlsFingerprint, lastError);
        }
    }

    public static bool OpenConnectTelegramLink(out string statusMessage)
    {
        string url = GetConnectTelegramUrl();
        bool ok = TelegramLinkLauncher.TryOpenProxyLink(url, out statusMessage);
        Log(ok ? $"[PROXY] {statusMessage}" : $"[PROXY ERROR] {statusMessage}");
        return ok;
    }

    public static string GetConnectTelegramUrl()
    {
        var s = SettingsManager.Instance;
        string rawHost = string.IsNullOrWhiteSpace(ActiveMode) ? s.TgWsProxyHost : _activeHost;
        string host = (rawHost == "0.0.0.0" || string.IsNullOrWhiteSpace(rawHost)) ? "127.0.0.1" : rawHost;
        string effectiveMode = IsRunning ? ActiveMode : s.ProxyMode;

        if (string.Equals(effectiveMode, "SOCKS5", StringComparison.OrdinalIgnoreCase))
        {
            int port = IsRunning ? ActivePort : s.Socks5ProxyPort;
            if (!string.IsNullOrWhiteSpace(s.ProxySocks5Username) && !string.IsNullOrWhiteSpace(s.ProxySocks5Password))
            {
                return $"tg://socks?server={host}&port={port}&user={Uri.EscapeDataString(s.ProxySocks5Username)}&pass={Uri.EscapeDataString(s.ProxySocks5Password)}";
            }
            return $"tg://socks?server={host}&port={port}";
        }
        else
        {
            int port = IsRunning ? ActivePort : s.TgWsProxyPort;
            string effectiveSecret = _engineInitialized
                ? MirrlyEngineNative.ReadAndFreeString(MirrlyEngineNative.GetSecretWithPrefix())
                : "";
            if (string.IsNullOrWhiteSpace(effectiveSecret))
            {
                string raw = NormalizeSecret(s.TgWsProxySecret);
                effectiveSecret = raw.StartsWith("dd", StringComparison.OrdinalIgnoreCase) ||
                                  raw.StartsWith("ee", StringComparison.OrdinalIgnoreCase)
                    ? raw
                    : $"dd{raw}";
            }
            return $"tg://proxy?server={host}&port={port}&secret={effectiveSecret}";
        }
    }

    public static string NormalizeSecret(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret)) return "";
        return secret.Trim().ToLowerInvariant();
    }

    private static JsonDocument? SafeParseJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonDocument.Parse(json); }
        catch { return null; }
    }

    private static ulong GetULong(JsonElement? el, string name)
    {
        if (el is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var prop))
        {
            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetUInt64(out var val)) return val;
        }
        return 0;
    }

    private static ulong GetULongAny(JsonElement? el, params string[] names)
    {
        if (el is not { ValueKind: JsonValueKind.Object } obj) return 0;
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var prop) &&
                prop.ValueKind == JsonValueKind.Number &&
                prop.TryGetUInt64(out var val))
            {
                return val;
            }
        }
        return 0;
    }

    private static void ExtractBalancerRouteTelemetry(
        JsonElement? balRoot,
        ref string activeEdge,
        ref int healthyDomains,
        ref int totalDomains,
        ref long? minRtt)
    {
        if (balRoot is not { ValueKind: JsonValueKind.Object } obj ||
            !obj.TryGetProperty("routes", out var routesEl) ||
            routesEl.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var uniqueDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var healthySet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long? bestHealthyRtt = null;
        long? bestAnyRtt = null;

        foreach (var route in routesEl.EnumerateArray())
        {
            if (route.ValueKind != JsonValueKind.Object) continue;

            if (string.IsNullOrEmpty(activeEdge))
            {
                string routeEdge = GetString(route, "active_domain");
                if (!string.IsNullOrEmpty(routeEdge))
                    activeEdge = routeEdge;
            }

            if (!route.TryGetProperty("rankings", out var rankingsEl) ||
                rankingsEl.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var rank in rankingsEl.EnumerateArray())
            {
                if (rank.ValueKind != JsonValueKind.Object) continue;

                string domain = GetString(rank, "domain");
                ulong consecFail = GetULong(rank, "consecutive_failures");
                if (!string.IsNullOrEmpty(domain))
                {
                    uniqueDomains.Add(domain);
                    if (consecFail == 0)
                        healthySet.Add(domain);
                }

                long? rtt = TryGetLong(rank, "probe_rtt_ms");
                if (rtt is > 0 and < 10_000)
                {
                    if (consecFail == 0 && (bestHealthyRtt == null || rtt.Value < bestHealthyRtt.Value))
                        bestHealthyRtt = rtt.Value;
                    if (bestAnyRtt == null || rtt.Value < bestAnyRtt.Value)
                        bestAnyRtt = rtt.Value;
                }
            }
        }

        if (totalDomains == 0 && uniqueDomains.Count > 0)
            totalDomains = uniqueDomains.Count;
        if (healthyDomains == 0 && healthySet.Count > 0)
            healthyDomains = healthySet.Count;
        if (minRtt is not (> 0 and < 10_000))
            minRtt = bestHealthyRtt ?? bestAnyRtt;
    }

    private static string ExtractAutoPilotPinnedEdgeDomain(JsonElement? calRoot)
    {
        if (calRoot is not { ValueKind: JsonValueKind.Object } root ||
            !root.TryGetProperty("applied_profile", out var profileEl) ||
            profileEl.ValueKind != JsonValueKind.Object ||
            !profileEl.TryGetProperty("flowseal_dc_domains", out var pinsEl) ||
            pinsEl.ValueKind != JsonValueKind.Array)
        {
            return "";
        }

        string fallback = "";
        foreach (var pin in pinsEl.EnumerateArray())
        {
            if (pin.ValueKind != JsonValueKind.Object) continue;
            string domain = GetString(pin, "domain");
            if (string.IsNullOrWhiteSpace(domain)) continue;

            if (string.IsNullOrEmpty(fallback))
                fallback = domain;

            long? dcId = TryGetLong(pin, "dc_id");
            bool isMedia = GetBool(pin, "is_media");
            if (dcId == 2 && !isMedia)
                return domain;
        }
        return fallback;
    }

    private static long? TryGetLong(JsonElement? el, string name)
    {
        if (el is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var prop))
        {
            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out var val)) return val;
        }
        return null;
    }

    private static bool GetBool(JsonElement? el, string name)
    {
        if (el is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var prop))
        {
            if (prop.ValueKind == JsonValueKind.True) return true;
            if (prop.ValueKind == JsonValueKind.False) return false;
        }
        return false;
    }

    private static string GetString(JsonElement? el, string name)
    {
        if (el is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty(name, out var prop))
        {
            if (prop.ValueKind == JsonValueKind.String) return prop.GetString() ?? "";
        }
        return "";
    }

    private static void Log(string message)
    {
        var formatted = $"{DateTime.Now:HH:mm:ss} {message}";
        lock (_logHistory)
        {
            _logHistory.Enqueue(formatted);
            while (_logHistory.Count > MaxLogHistory)
            {
                _logHistory.Dequeue();
            }
        }
        OnLogReceived?.Invoke(formatted);
    }

    public static IReadOnlyList<string> GetLogHistory()
    {
        lock (_logHistory)
        {
            return _logHistory.ToArray();
        }
    }
}
