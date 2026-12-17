using System;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretMirrlyGUI.Services;

public static class NetworkMonitorService
{
    private static Timer? _debounceTimer;
    private static bool _isMonitoring = false;
    private static readonly object _lockObj = new();

    public static event Action<string>? OnNetworkConnecting;
    public static event Action<bool, bool, string, string>? OnNetworkResult;

    public static void StartMonitoring()
    {
        lock (_lockObj)
        {
            if (_isMonitoring) return;
            _isMonitoring = true;

            try
            {
                NetworkChange.NetworkAddressChanged += NetworkChange_NetworkAddressChanged;
                System.Diagnostics.Debug.WriteLine("[NetworkMonitorService] Started monitoring network changes.");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NetworkMonitorService] Error starting listener: {ex.Message}");
            }
        }
    }

    public static void StopMonitoring()
    {
        lock (_lockObj)
        {
            if (!_isMonitoring) return;
            _isMonitoring = false;

            try
            {
                NetworkChange.NetworkAddressChanged -= NetworkChange_NetworkAddressChanged;
                _debounceTimer?.Dispose();
                _debounceTimer = null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[NetworkMonitorService] Error stopping listener: {ex.Message}");
            }
        }
    }

    private static void NetworkChange_NetworkAddressChanged(object? sender, EventArgs e)
    {
        lock (_lockObj)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = new Timer(OnDebouncedNetworkChange, null, 2500, Timeout.Infinite);
        }
    }

    private static async void OnDebouncedNetworkChange(object? state)
    {
        bool dpiWasRunning = ZapretService.IsRunning;
        bool tgWasRunning = TgWsProxyService.IsRunning;

        if (!dpiWasRunning && !tgWasRunning)
        {
            return;
        }

        System.Diagnostics.Debug.WriteLine("[NetworkMonitorService] Network change detected. Updating active bypasses...");
        OnNetworkConnecting?.Invoke("Переподключение...");

        try
        {
            if (dpiWasRunning)
            {
                var activePreset = SettingsManager.Instance.LastSelectedPreset;
                var gf = PresetManager.GetGameFilterConfig();
                ZapretService.StopBypass();
                await Task.Delay(400);
                ZapretService.StartBypass(activePreset, gf.Mode);
            }

            if (tgWasRunning)
            {
                // mirrlyengine supports in-place network handover without restarting the listener.
                TgWsProxyService.NotifyNetworkChanged();
            }

            string dpiPingText = "";
            bool dpiSuccess = false;
            if (dpiWasRunning)
            {
                var dpiProbe = await NetworkLatencyService.MeasureHttpSniLatencyAsync("YouTube", "https://www.youtube.com/generate_204", 1500);
                dpiSuccess = dpiProbe.IsSuccess;
                dpiPingText = dpiProbe.FormattedText;
            }

            string tgPingText = "";
            bool tgSuccess = false;
            if (tgWasRunning)
            {
                var tgProbe = await NetworkLatencyService.MeasureTgProxyDcLatencyAsync("DC2", TgWsProxyService.ActivePort, 2200);
                tgSuccess = tgProbe.IsSuccess;
                tgPingText = tgProbe.LatencyMs >= 0
                    ? $"{tgProbe.LatencyMs} {LocalizationService.T("мс", "ms")}"
                    : (tgProbe.IsProxyActiveNoRtt ? "OK" : "--");
            }

            OnNetworkResult?.Invoke(dpiSuccess, tgSuccess, dpiPingText, tgPingText);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[NetworkMonitorService] Error during network handover: {ex.Message}");
            OnNetworkResult?.Invoke(false, false, "Ошибка", "Ошибка");
        }
    }
}
