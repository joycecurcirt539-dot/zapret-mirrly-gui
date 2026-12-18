using System;
using System.Diagnostics;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Security.Authentication;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretMirrlyGUI.Services;

public class LatencyResult
{
    public string TargetName { get; set; } = "";
    public string Url { get; set; } = "";
    public long LatencyMs { get; set; } = -1;
    public bool IsBlocked { get; set; } = false;
    public bool IsTlsError { get; set; } = false;
    public bool IsProxyActiveNoRtt { get; set; } = false;
    public bool IsSuccess => (LatencyMs >= 0 || IsProxyActiveNoRtt) && !IsBlocked && !IsTlsError;

    public string FormattedText =>
        IsTlsError ? LocalizationService.T("Ошибка TLS", "TLS error") :
        IsBlocked ? LocalizationService.T("Заблокирован", "Blocked") :
        (LatencyMs >= 0 ? $"{LatencyMs} {LocalizationService.T("мс", "ms")}" :
        (IsProxyActiveNoRtt ? "OK" : LocalizationService.T("Недоступен", "Unavailable")));
}

public static class NetworkLatencyService
{
    private static readonly HttpClient _httpClient;

    static NetworkLatencyService()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false // Direct check to test DPI behavior with strict OS TLS validation
        };
        _httpClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(3)
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretMirrlyGUI/2.1.3");
    }

    private static bool HasAuthenticationException(Exception ex)
    {
        for (Exception? cur = ex; cur != null; cur = cur.InnerException)
        {
            if (cur is AuthenticationException)
                return true;
        }
        return false;
    }

    public static async Task<LatencyResult> MeasureHttpSniLatencyAsync(string targetName, string url, int timeoutMs = 2500)
    {
        var result = new LatencyResult
        {
            TargetName = targetName,
            Url = url,
            LatencyMs = -1,
            IsBlocked = false,
            IsTlsError = false
        };

        var sw = Stopwatch.StartNew();
        using var cts = new CancellationTokenSource(timeoutMs);

        try
        {
            using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            sw.Stop();

            if (response.IsSuccessStatusCode || (int)response.StatusCode < 500)
            {
                result.LatencyMs = sw.ElapsedMilliseconds;
                result.IsBlocked = false;
            }
            else
            {
                result.LatencyMs = -1;
                result.IsBlocked = true;
            }
        }
        catch (AuthenticationException)
        {
            sw.Stop();
            result.LatencyMs = -1;
            result.IsBlocked = false;
            result.IsTlsError = true;
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            result.LatencyMs = -1;
            result.IsBlocked = true;
            result.IsTlsError = false;
        }
        catch (HttpRequestException ex)
        {
            sw.Stop();
            result.LatencyMs = -1;
            if (HasAuthenticationException(ex))
            {
                result.IsTlsError = true;
                result.IsBlocked = false;
            }
            else
            {
                result.IsTlsError = false;
                result.IsBlocked = true;
            }
        }
        catch (Exception)
        {
            sw.Stop();
            result.LatencyMs = -1;
            result.IsBlocked = true;
            result.IsTlsError = false;
        }

        return result;
    }

    public static async Task<int> MeasurePacketLossAsync(string host = "1.1.1.1", int attempts = 3, int timeoutMs = 800)
    {
        int lost = 0;
        using var pinger = new Ping();

        for (int i = 0; i < attempts; i++)
        {
            try
            {
                var reply = await pinger.SendPingAsync(host, timeoutMs);
                if (reply.Status != IPStatus.Success)
                {
                    lost++;
                }
            }
            catch
            {
                lost++;
            }
        }

        return (int)Math.Round((double)lost / attempts * 100.0);
    }

    /// <summary>
    /// Measures Telegram proxy latency using mirrlyengine balancer telemetry, active edge transport probe,
    /// or local listener verification as a non-deceptive alive fallback.
    /// </summary>
    public static Task<LatencyResult> MeasureTgProxyDcLatencyAsync(string dcName, int localProxyPort, int timeoutMs = 2000)
    {
        return Task.Run(() =>
        {
            int effectivePort = TgWsProxyService.ActivePort > 0 ? TgWsProxyService.ActivePort : localProxyPort;
            var result = new LatencyResult
            {
                TargetName = dcName,
                Url = $"127.0.0.1:{effectivePort}",
                LatencyMs = -1,
                IsBlocked = !TgWsProxyService.IsRunning
            };

            if (!TgWsProxyService.IsRunning)
            {
                return result;
            }

            try
            {
                var stats = TgWsProxyService.GetStatsSnapshot();
                if (stats.MinRttMs is > 0 and < 10_000)
                {
                    result.LatencyMs = stats.MinRttMs.Value;
                    result.IsBlocked = false;
                    return result;
                }

                // Probe the real active proxy uplink (Flowseal Anycast CDN or Worker), never direct blocked DC IPs.
                var (probeMode, domain) = TgWsProxyService.GetEffectiveTransportProbeTarget();
                string probeJson = MirrlyEngineNative.ReadAndFreeString(
                    MirrlyEngineNative.ProbeTransportHealth(probeMode, domain, Math.Clamp(timeoutMs, 1000, 4000)));
                if (TryExtractAliveRtt(probeJson, out long probeRtt))
                {
                    result.LatencyMs = Math.Max(1, probeRtt);
                    result.IsBlocked = false;
                    return result;
                }

                // Re-read balancer stats in case background warm-up or probe updated domain rankings.
                stats = TgWsProxyService.GetStatsSnapshot();
                if (stats.MinRttMs is > 0 and < 10_000)
                {
                    result.LatencyMs = stats.MinRttMs.Value;
                    result.IsBlocked = false;
                    return result;
                }

                if (!string.IsNullOrWhiteSpace(stats.ActiveEdgeDomain))
                {
                    string edgeJson = MirrlyEngineNative.ReadAndFreeString(
                        MirrlyEngineNative.PingHost(stats.ActiveEdgeDomain, 443, Math.Clamp(timeoutMs, 600, 1200)));
                    if (TryExtractRtt(edgeJson, out long edgeRtt))
                    {
                        result.LatencyMs = Math.Max(1, edgeRtt);
                        result.IsBlocked = false;
                        return result;
                    }
                }

                // Honest alive fallback: proxy is running & healthy/listening even if edge RTT hasn't settled yet.
                if (TgWsProxyService.IsRunning &&
                    (stats.HealthyDomains > 0 || stats.PlaneChatsOk || stats.TotalConns > 0 || TgWsProxyService.IsLocalListenerReachable(250)))
                {
                    result.LatencyMs = -1;
                    result.IsProxyActiveNoRtt = true;
                    result.IsBlocked = false;
                    return result;
                }
            }
            catch { }

            result.LatencyMs = -1;
            result.IsBlocked = true;
            return result;
        });
    }

    private static bool TryExtractAliveRtt(string json, out long rttMs)
    {
        rttMs = -1;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("alive", out var aliveProp) && aliveProp.ValueKind == JsonValueKind.True)
            {
                if (root.TryGetProperty("rtt_ms", out var rttProp) &&
                    rttProp.TryGetInt64(out var rtt) && rtt >= 0)
                {
                    rttMs = rtt;
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    private static bool TryExtractRtt(string json, out long rttMs)
    {
        rttMs = -1;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("rtt_ms", out var rttProp) &&
                rttProp.TryGetInt64(out var rtt) && rtt >= 0)
            {
                rttMs = rtt;
                return true;
            }
            if (root.TryGetProperty("latency_ms", out var latProp) &&
                latProp.TryGetInt64(out var lat) && lat >= 0)
            {
                rttMs = lat;
                return true;
            }
        }
        catch { }
        return false;
    }
}
