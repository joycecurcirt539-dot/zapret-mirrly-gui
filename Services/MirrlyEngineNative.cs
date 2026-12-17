using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ZapretMirrlyGUI.Services;

public static class MirrlyEngineNative
{
    public const int MIRRLY_LOG_INFO = 0;
    public const int MIRRLY_LOG_WARN = 1;
    public const int MIRRLY_LOG_ERROR = 2;
    public const int MIRRLY_LOG_DEBUG = 3;

    public const int MIRRLY_SOCKS5_UPLINK_WORKER = 0;
    public const int MIRRLY_SOCKS5_UPLINK_FLOWSEAL = 1;

    public const int MIRRLY_MEDIA_GATEWAY_DEFAULT = 0;
    public const int MIRRLY_MEDIA_GATEWAY_FLOWSEAL_220 = 1;
    public const int MIRRLY_MEDIA_GATEWAY_PASSTHROUGH = 2;

    public const int MIRRLY_START_OK = 0;
    public const int MIRRLY_START_ERR_GENERAL = -1;
    public const int MIRRLY_START_ERR_ADDR_IN_USE = -3;
    public const int MIRRLY_START_ERR_PERMISSION_DENIED = -4;
    public const int MIRRLY_START_ERR_OTHER = -5;

    public const int MIRRLY_AUTOPILOT_OFF = 0;
    public const int MIRRLY_AUTOPILOT_FULL_AUTO = 1;
    public const int MIRRLY_AUTOPILOT_EMERGENCY_RESCUE = 2;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void LogCallback(int level, IntPtr message, IntPtr userData);

    private static bool _resolverRegistered;
    private static readonly object _resolverLock = new();

    static MirrlyEngineNative()
    {
        EnsureResolverRegistered();
    }

    public static void EnsureResolverRegistered()
    {
        lock (_resolverLock)
        {
            if (_resolverRegistered) return;
            _resolverRegistered = true;
            NativeLibrary.SetDllImportResolver(typeof(MirrlyEngineNative).Assembly, ResolveNativeLibrary);
        }
    }

    private static IntPtr ResolveNativeLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, "mirrlyengine", StringComparison.OrdinalIgnoreCase))
            return IntPtr.Zero;

        string[] candidates =
        {
            AssetsExtractor.GetMirrlyEngineDllPath(),
            Path.Combine(AppContext.BaseDirectory, "mirrlyengine.dll"),
            Path.Combine(AppContext.BaseDirectory, "Assets", "mirrlyengine.dll")
        };

        foreach (var path in candidates)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                if (NativeLibrary.TryLoad(path, out var handle))
                    return handle;
            }
        }

        return IntPtr.Zero;
    }

    public static string ReadAndFreeString(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return "";
        try
        {
            return Marshal.PtrToStringUTF8(ptr) ?? "";
        }
        finally
        {
            FreeString(ptr);
        }
    }

    // ── Lifecycle & Ports ──────────────────────────────────────────────────────

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetLogCallback(LogCallback? callback, IntPtr userData);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int StartProxy(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string host,
        int port,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string dcIps,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string secret,
        int verbose);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int StartSocks5Proxy(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string host,
        int port,
        int verbose);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int GetMtprotoListenPort();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int GetSocks5ListenPort();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int StopProxy();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int StopMtprotoProxy();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int StopSocks5Proxy();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr GetLastStartError();

    // ── Network Recovery, Pool & Buffers ──────────────────────────────────────

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void ResetNetworkSockets();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetScreenState(int screenOn, int powerSaveMode);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetNetworkProfile(int isMobile);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SetNetworkProfileJson([MarshalAs(UnmanagedType.LPUTF8Str)] string json);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetNetworkGeneration(long generation);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SetMtprotoStandbyPerActiveSlot(int size);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SetPoolSize(int size);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SetSocketBufferSizes(int recvSize, int sendSize);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SetMaxSocketBufferCeiling(int ceiling);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetTcpNoDelay(int enabled);

    // ── Cloudflare / TLS / Secret / SOCKS5 / Media Rescue / DoH ───────────────

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetCfProxyCacheDir([MarshalAs(UnmanagedType.LPUTF8Str)] string cacheDir);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetCfProxyConfig(int enabled, [MarshalAs(UnmanagedType.LPUTF8Str)] string userDomain);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetFlowsealPerDcEnabled(int enabled);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetTlsEnabled(int enabled);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetTlsRecordPaddingEnabled(int enabled);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetTlsClientHelloSplitEnabled(int enabled);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetTlsSplitOptions(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string mode,
        int delayMs,
        int recordFragment);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SetTlsFingerprintProfile([MarshalAs(UnmanagedType.LPUTF8Str)] string profile);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr GetTlsFingerprintProfile();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int SetSecret([MarshalAs(UnmanagedType.LPUTF8Str)] string secret);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr GetSecretWithPrefix();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetSocks5Auth(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string username,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string password);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetSocks5Optimistic(int enabled);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetSocks5UplinkMode(int mode);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetTlsSplitAllDomainsEnabled(int enabled);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetWsHttpFallbackEnabled(int enabled);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetMediaGatewayMode(int mode);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetSocks5SafeMediaHandshakeEnabled(int enabled);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetMediaCdnStripeEnabled(int enabled);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetDohMode([MarshalAs(UnmanagedType.LPUTF8Str)] string mode);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr GetDohMode();

    // ── Auto-Pilot & Telemetry & Probes ───────────────────────────────────────

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void SetAutoPilotMode(int mode);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int GetAutoPilotMode();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern int StartAutoCalibration(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string networkKey,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string localMode,
        int forceRecalibrate,
        int timeoutMs);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void CancelAutoCalibration();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr GetAutoCalibrationStatusJson();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void ResetAutoCalibrationCache();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr GetStatsJson();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr GetDomainBalancerStatusJson();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr GetEngineSettingsJson();

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr PingHost(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string host,
        int port,
        int timeoutMs);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr ProbeTransportHealth(
        int mode,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string domain,
        int timeoutMs);

    [DllImport("mirrlyengine", CallingConvention = CallingConvention.Cdecl)]
    public static extern void FreeString(IntPtr ptr);
}
