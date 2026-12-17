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
    public bool IsSuccess => LatencyMs >= 0 && !IsBlocked && !IsTlsError;

    public string FormattedText =>
        IsTlsError ? LocalizationService.T("Ошибка TLS", "TLS error") :
        IsBlocked ? LocalizationService.T("Заблокирован", "Blocked") :
        (IsSuccess ? $"{LatencyMs} {LocalizationService.T("мс", "ms")}" : LocalizationService.T("Недоступен", "Unavailable"));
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
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretMirrlyGUI/2.0.1");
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
    /// Measures Telegram DC latency using mirrlyengine balancer telemetry or native PingHost probe.
    /// </summary>
    public static Task<LatencyResult> MeasureTgProxyDcLatencyAsync(string dcName, int localProxyPort, int timeoutMs = 2000)
    {
        return Task.Run(() =>
        {
            var result = new LatencyResult
            {
                TargetName = dcName,
                Url = $"127.0.0.1:{localProxyPort}",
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

                string dcIp = dcName.Equals("DC4", StringComparison.OrdinalIgnoreCase)
                    ? "149.154.167.91"
                    : "149.154.167.51";
                string json = MirrlyEngineNative.ReadAndFreeString(
                    MirrlyEngineNative.PingHost(dcIp, 443, timeoutMs));

                if (!string.IsNullOrWhiteSpace(json))
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("rtt_ms", out var rttProp) &&
                        rttProp.TryGetInt64(out var rtt) && rtt >= 0)
                    {
                        result.LatencyMs = rtt;
                        result.IsBlocked = false;
                        return result;
                    }
                    if (doc.RootElement.TryGetProperty("latency_ms", out var latProp) &&
                        latProp.TryGetInt64(out var lat) && lat >= 0)
                    {
                        result.LatencyMs = lat;
                        result.IsBlocked = false;
                        return result;
                    }
                }
            }
            catch { }

            result.LatencyMs = -1;
            result.IsBlocked = true;
            return result;
        });
    }
}
