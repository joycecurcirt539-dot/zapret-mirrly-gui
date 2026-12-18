using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretMirrlyGUI.Services;

public enum DiagnosticEventType
{
    Log,
    PresetStarted,
    PresetFinished,
    TargetTested,
    AllDone
}

public record DiagnosticProgressEvent(
    DiagnosticEventType Type,
    string Message,
    bool IsError = false,
    string? PresetName = null,
    PresetResult? Result = null,
    string? ReportPath = null);

public class DiagnosticOptions
{
    public string TestType { get; init; } = "standard";
    public List<string> Presets { get; init; } = new();
    public int TimeoutSeconds { get; init; } = 5;
    public int InitDelaySeconds { get; init; } = 3;
    public string GameFilterMode { get; init; } = "disabled";
    public string CustomDpiHost { get; init; } = "";
}

public record PresetResult(
    string PresetName,
    int Ok,
    int Fail,
    int Unsup,
    int Blocked,
    long AvgPingMs,
    bool IsDpi = false);

public record TargetConfig(string Name, string? Url, string? PingHost);

internal record DpiTarget(string Id, string Provider, string Country, string Host);

// ── Diagnostic Engine (Flowseal v2.0.0 utils/test zapret.ps1 Parity) ──────────

public static class DiagnosticEngine
{
    private static readonly int MaxParallel = Math.Min(16, Math.Max(8, Environment.ProcessorCount * 2));

    public static async Task RunAsync(
        DiagnosticOptions options,
        IProgress<DiagnosticProgressEvent> progress,
        CancellationToken ct)
    {
        var root = ZapretService.FindZapretRoot();
        var listsDir = ZapretService.FindListsDirectory();
        var curlPath = FindCurl(root);
        var startedAt = DateTimeOffset.Now;

        PresetManager.EnsureUserListsExist();
        ZapretService.EnableTcpTimestamps();

        string ytWsMode = PresetManager.GetYoutubeWsMode();
        string originalIpset = PresetManager.GetIpsetStatus();

        Log(progress, $"[INFO] Движок тестирования: {curlPath}");
        Log(progress, $"[INFO] Ядро Zapret: Flowseal {ZapretService.GetLocalZapretVersion()} (winws2.exe)");
        Log(progress, $"[INFO] Режим проверки: {options.TestType.ToUpperInvariant()} | YouTube WS: {ytWsMode} | IPSet: {originalIpset}");

        if (!string.Equals(ytWsMode, "disabled", StringComparison.OrdinalIgnoreCase) &&
            options.TestType == "standard")
        {
            Log(progress, "[NOTE] При активном YouTube WS статус YouTubeVideoRedirect в тестах может отображаться некорректно — проверяйте видео по факту.");
        }

        var ipsetFlagFile = Path.Combine(root, "ipset_switched.flag");
        bool ipsetSwitched = false;

        if (File.Exists(ipsetFlagFile))
        {
            Log(progress, "[INFO] Обнаружен флаг незавершенного теста ipset. Восстанавливаем...");
            RestoreIpset(listsDir);
            TryDelete(ipsetFlagFile);
            originalIpset = PresetManager.GetIpsetStatus();
        }

        // Flowseal v2.0.0 switches ipset to 'any' ONLY for DPI TCP 16-20 suite.
        if (options.TestType == "dpi" && originalIpset != "any")
        {
            Log(progress, $"[WARN] IPSet находится в режиме '{originalIpset}'. Временно переключаем в 'any' для точного DPI-теста...");
            SwitchIpsetToAny(listsDir);
            File.WriteAllText(ipsetFlagFile, "", Encoding.UTF8);
            ipsetSwitched = true;
        }

        var standardTargets = options.TestType == "standard" ? LoadTargets(root) : new List<TargetConfig>();
        var dpiTargets = options.TestType == "dpi" ? await BuildDpiTargetsAsync(options.CustomDpiHost, options.TimeoutSeconds, progress, ct) : new List<DpiTarget>();

        if (options.TestType == "standard")
            Log(progress, $"[INFO] Загружено целей из targets.txt: {standardTargets.Count}");
        else
            Log(progress, $"[INFO] Загружено DPI-целей (TCP 16-20): {dpiTargets.Count}");

        var allResults = new List<(PresetResult Result, List<string> DetailLines)>();
        var failedConfigs = new List<string>();
        string? reportPath = null;

        try
        {
            int configNum = 0;
            foreach (var preset in options.Presets)
            {
                ct.ThrowIfCancellationRequested();
                configNum++;

                Log(progress, "");
                Log(progress, "--------------------------------------------------------------");
                Log(progress, $"  [{configNum}/{options.Presets.Count}] {preset}");
                Log(progress, "--------------------------------------------------------------");

                progress.Report(new DiagnosticProgressEvent(
                    DiagnosticEventType.PresetStarted, $"[START] Проверка стратегии: {preset}", PresetName: preset));

                ZapretService.KillAllWinwsProcesses();
                await Task.Delay(120, ct);

                using var winws = StartWinwsForPreset(root, preset, options.GameFilterMode, progress);
                if (winws == null || !await WaitWinwsReadyAsync(winws, ct))
                {
                    failedConfigs.Add(preset);
                    Log(progress, $"[SKIP] Стратегия '{preset}' не запустилась (winws2.exe недоступен).", isError: true);
                    try { if (winws != null && !winws.HasExited) winws.Kill(true); } catch { }
                    continue;
                }

                Log(progress, "[INFO] Тестирование с изоляцией от прокси (--noproxy *)...");

                if (options.TestType == "dpi")
                {
                    var (result, details) = await RunDpiTestsAsync(curlPath, dpiTargets, options.TimeoutSeconds, preset, progress, ct);
                    allResults.Add((result, details));
                    Log(progress, $"  -> Итог '{preset}': OK={result.Ok}, Fail={result.Fail}, Unsup={result.Unsup}, Blocked={result.Blocked}");
                    progress.Report(new DiagnosticProgressEvent(
                        DiagnosticEventType.PresetFinished, "", PresetName: preset, Result: result));
                }
                else
                {
                    var (result, details) = await RunStandardTestsAsync(curlPath, standardTargets, options.TimeoutSeconds, preset, progress, ct);
                    allResults.Add((result, details));
                    Log(progress, $"  -> Итог '{preset}': OK={result.Ok}, Fail={result.Fail}, Unsup={result.Unsup}, AvgPing={(result.AvgPingMs >= 0 ? $"{result.AvgPingMs} мс" : "н/д")}");
                    progress.Report(new DiagnosticProgressEvent(
                        DiagnosticEventType.PresetFinished, "", PresetName: preset, Result: result));
                }

                try { if (!winws.HasExited) winws.Kill(true); } catch { }
            }

            reportPath = SaveReport(root, startedAt, options, originalIpset, ytWsMode,
                options.TestType == "dpi" ? dpiTargets.Count : standardTargets.Count,
                failedConfigs, allResults);

            Log(progress, "");
            Log(progress, "==============================================================");
            Log(progress, "[DONE] Все проверки успешно завершены.");
            if (!string.IsNullOrEmpty(reportPath))
            {
                Log(progress, $"[REPORT] Отчет сохранен: {reportPath}");
            }
            Log(progress, "==============================================================");

            progress.Report(new DiagnosticProgressEvent(
                DiagnosticEventType.AllDone, "Все тесты завершены", ReportPath: reportPath));
        }
        finally
        {
            ZapretService.KillAllWinwsProcesses();
            if (ipsetSwitched)
            {
                Log(progress, "[INFO] Восстанавливаем исходный статус IPSet...");
                RestoreIpset(listsDir);
                TryDelete(ipsetFlagFile);
            }
        }
    }

    // ── Standard HTTP / TLS / Ping Suite (Flowseal v2.0.0) ─────────────────────

    private static async Task<(PresetResult Result, List<string> Details)> RunStandardTestsAsync(
        string curlPath, List<TargetConfig> targets, int timeoutSec, string presetName,
        IProgress<DiagnosticProgressEvent> progress, CancellationToken ct)
    {
        int totalOk = 0, totalFail = 0, totalUnsup = 0;
        long totalPing = 0;
        int pingCount = 0;
        var lockObj = new object();
        var detailLines = new List<string>();
        using var sem = new SemaphoreSlim(MaxParallel, MaxParallel);

        var tests = new[]
        {
            new { Label = "HTTP",   Args = new[] { "--http1.1" } },
            new { Label = "TLS1.2", Args = new[] { "--tlsv1.2", "--tls-max", "1.2" } },
            new { Label = "TLS1.3", Args = new[] { "--tlsv1.3", "--tls-max", "1.3" } }
        };

        int connectTimeoutSec = Math.Min(2, timeoutSec);
        int maxNameLen = Math.Max(18, targets.Max(t => t.Name.Length));

        var tasks = targets.Select(async target =>
        {
            ct.ThrowIfCancellationRequested();

            int ok = 0, fail = 0, unsup = 0;
            long pingMs = -1;
            var httpParts = new List<string>();

            if (target.Url != null)
            {
                var testTasks = tests.Select(async test =>
                {
                    await sem.WaitAsync(ct);
                    try
                    {
                        // Flowseal v2.0.0 PR #18889: isolate tests from any local/system proxy (-q --noproxy *)
                        // and keep certificate validation active so SSL hijacking is caught as SSL.
                        var argsList = new List<string>
                        {
                            "-q", "--noproxy", "*",
                            "-I", "-s", "--show-error",
                            "-m", timeoutSec.ToString(CultureInfo.InvariantCulture),
                            "--connect-timeout", connectTimeoutSec.ToString(CultureInfo.InvariantCulture),
                            "-o", "NUL",
                            "-w", "%{http_code}"
                        };
                        argsList.AddRange(test.Args);
                        argsList.Add(target.Url);

                        var (outStr, errStr, exit) = await RunCurlAsync(curlPath, argsList.ToArray(), ct);

                        bool dnsHijack = Regex.IsMatch(errStr,
                            @"Could not resolve host|certificate|SSL certificate problem|self[- ]?signed|certificate verify failed|unable to get local issuer certificate",
                            RegexOptions.IgnoreCase);

                        bool unsupported = (exit == 35) || Regex.IsMatch(errStr,
                            @"does not support|not supported|protocol\s+'?.+'?\s+not\s+supported|unsupported protocol|TLS.*not supported|Unrecognized option|Unknown option|unsupported option|unsupported feature|schannel",
                            RegexOptions.IgnoreCase);

                        lock (httpParts)
                        {
                            if (dnsHijack)
                            {
                                fail++;
                                httpParts.Add($"{test.Label}:SSL  ");
                            }
                            else if (unsupported)
                            {
                                unsup++;
                                httpParts.Add($"{test.Label}:UNSUP");
                            }
                            else if (exit == 0)
                            {
                                ok++;
                                httpParts.Add($"{test.Label}:OK   ");
                            }
                            else
                            {
                                fail++;
                                httpParts.Add($"{test.Label}:ERROR");
                            }
                        }
                    }
                    finally { sem.Release(); }
                });

                await Task.WhenAll(testTasks);
            }

            if (target.PingHost != null)
            {
                await sem.WaitAsync(ct);
                try { pingMs = await MeasurePingAsync(target.PingHost, Math.Min(1000, timeoutSec * 1000), ct); }
                finally { sem.Release(); }
            }

            string httpStr = target.Url != null ? string.Join(" ", httpParts) + " | " : "";
            string pingStr = target.PingHost == null ? "n/a" :
                             pingMs >= 0 ? $"{pingMs} ms" : "Timeout";
            string line = $"  {target.Name.PadRight(maxNameLen)} : {httpStr}Ping: {pingStr}";

            progress.Report(new DiagnosticProgressEvent(DiagnosticEventType.TargetTested, line));

            lock (lockObj)
            {
                detailLines.Add(line);
                totalOk += ok;
                totalFail += fail;
                totalUnsup += unsup;
                if (pingMs >= 0) { totalPing += pingMs; pingCount++; }
            }
        }).ToList();

        await Task.WhenAll(tasks);
        long avgPing = pingCount > 0 ? totalPing / pingCount : -1;
        return (new PresetResult(presetName, totalOk, totalFail, totalUnsup, 0, avgPing, IsDpi: false), detailLines);
    }

    // ── DPI TCP 16-20KB Suite (hyperion-cs/dpi-checkers suite.v2.json) ─────────

    private static async Task<List<DpiTarget>> BuildDpiTargetsAsync(
        string customHost, int timeoutSec, IProgress<DiagnosticProgressEvent> progress, CancellationToken ct)
    {
        var targets = new List<DpiTarget>();
        if (!string.IsNullOrWhiteSpace(customHost))
        {
            var host = Regex.Replace(customHost.Trim(), @"^https?://", "").TrimEnd('/');
            targets.Add(new DpiTarget("CUSTOM", "Custom", "USER", host));
            return targets;
        }

        const string suiteUrl = "https://hyperion-cs.github.io/dpi-checkers/ru/tcp-16-20/suite.v2.json";
        try
        {
            using var handler = new HttpClientHandler { UseProxy = false };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(Math.Max(5, timeoutSec)) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretMirrlyGUI/2.1.3");
            var json = await client.GetStringAsync(suiteUrl, ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    string id = el.TryGetProperty("id", out var idP) ? (idP.GetString() ?? "") : "";
                    string provider = el.TryGetProperty("provider", out var prP) ? (prP.GetString() ?? "") : "";
                    string country = el.TryGetProperty("country", out var coP) ? (coP.GetString() ?? "") : "";
                    string host = el.TryGetProperty("host", out var hoP) ? (hoP.GetString() ?? "") : "";
                    if (!string.IsNullOrWhiteSpace(host))
                    {
                        targets.Add(new DpiTarget(id, provider, country, host));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log(progress, $"[WARN] Не удалось загрузить suite.v2.json ({ex.Message}). Используем резервный список целей.");
        }

        if (targets.Count == 0)
        {
            targets.AddRange(new[]
            {
                new DpiTarget("YT", "YouTube", "US", "www.youtube.com"),
                new DpiTarget("DC", "Discord", "US", "gateway.discord.gg"),
                new DpiTarget("CF", "Cloudflare", "US", "cdnjs.cloudflare.com"),
                new DpiTarget("GH", "GitHub", "US", "github.com"),
                new DpiTarget("IG", "Meta", "US", "www.instagram.com")
            });
        }

        return targets;
    }

    private static async Task<(PresetResult Result, List<string> Details)> RunDpiTestsAsync(
        string curlPath, List<DpiTarget> targets, int timeoutSec, string presetName,
        IProgress<DiagnosticProgressEvent> progress, CancellationToken ct)
    {
        const int rangeBytes = 65536;
        var rangeSpec = $"0-{rangeBytes - 1}";
        var payload = new byte[rangeBytes];
        RandomNumberGenerator.Fill(payload);
        var payloadFile = Path.GetTempFileName();
        await File.WriteAllBytesAsync(payloadFile, payload, ct);

        int totalOk = 0, totalFail = 0, totalBlocked = 0, totalUnsup = 0;
        var lockObj = new object();
        var detailLines = new List<string>();
        using var sem = new SemaphoreSlim(MaxParallel, MaxParallel);

        var tests = new[]
        {
            new { Label = "HTTP",   Args = new[] { "--http1.1" } },
            new { Label = "TLS1.2", Args = new[] { "--tlsv1.2", "--tls-max", "1.2" } },
            new { Label = "TLS1.3", Args = new[] { "--tlsv1.3", "--tls-max", "1.3" } }
        };

        int connectTimeoutSec = Math.Min(3, timeoutSec);

        try
        {
            var tasks = targets.Select(async target =>
            {
                ct.ThrowIfCancellationRequested();

                int ok = 0, fail = 0, blockedCount = 0, unsup = 0;
                var httpParts = new List<string>();
                var targetReportLines = new List<string>
                {
                    string.IsNullOrWhiteSpace(target.Country)
                        ? $"  Target: {target.Id} ({target.Provider})"
                        : $"  Target: [{target.Country}] {target.Id} ({target.Provider})"
                };

                foreach (var test in tests)
                {
                    await sem.WaitAsync(ct);
                    try
                    {
                        var argsList = new List<string>
                        {
                            "-q", "--noproxy", "*",
                            "--range", rangeSpec,
                            "-m", timeoutSec.ToString(CultureInfo.InvariantCulture),
                            "--connect-timeout", connectTimeoutSec.ToString(CultureInfo.InvariantCulture),
                            "-w", "%{http_code} %{size_upload} %{size_download} %{time_total}",
                            "-o", "NUL",
                            "-X", "POST",
                            "--data-binary", $"@{payloadFile}",
                            "-s"
                        };
                        argsList.AddRange(test.Args);
                        argsList.Add($"https://{target.Host}");

                        var (outStr, errStr, exit) = await RunCurlAsync(curlPath, argsList.ToArray(), ct);
                        ParseDpiOutput(outStr, errStr, exit, out string code, out long upBytes, out long downBytes, out double time);

                        bool unsupported = code == "UNSUP" || exit == 35 || Regex.IsMatch(errStr,
                            @"not supported|does not support|protocol\s+'.+'\s+not\s+supported|unsupported protocol|TLS.*not supported|Unrecognized option|Unknown option|unsupported option|unsupported feature|schannel|SSL",
                            RegexOptions.IgnoreCase);

                        string status;
                        if (upBytes > 0 && downBytes == 0 && time >= timeoutSec && exit != 0)
                        {
                            status = "LIKELY_BLOCKED";
                            blockedCount++;
                            httpParts.Add($"{test.Label}:BLOCKED");
                        }
                        else if (unsupported)
                        {
                            status = "UNSUPPORTED";
                            unsup++;
                            httpParts.Add($"{test.Label}:UNSUP");
                        }
                        else if (exit != 0 || code == "ERR" || code == "NA")
                        {
                            status = "FAIL";
                            fail++;
                            httpParts.Add($"{test.Label}:FAIL");
                        }
                        else
                        {
                            status = "OK";
                            ok++;
                            httpParts.Add($"{test.Label}:OK");
                        }

                        double upKb = Math.Round(upBytes / 1024.0, 1);
                        double downKb = Math.Round(downBytes / 1024.0, 1);
                        targetReportLines.Add($"    {test.Label}: code={code}  up={upKb} KB  down={downKb} KB  time={time:F2}s  status={status}");
                    }
                    finally { sem.Release(); }
                }

                string summaryLine = $"  [{target.Provider}] {target.Id.PadRight(18)} {string.Join("  ", httpParts)}";
                progress.Report(new DiagnosticProgressEvent(DiagnosticEventType.TargetTested, summaryLine));

                lock (lockObj)
                {
                    detailLines.AddRange(targetReportLines);
                    totalOk += ok;
                    totalFail += fail;
                    totalBlocked += blockedCount;
                    totalUnsup += unsup;
                }
            }).ToList();

            await Task.WhenAll(tasks);
        }
        finally
        {
            TryDelete(payloadFile);
        }

        return (new PresetResult(presetName, totalOk, totalFail, totalUnsup, totalBlocked, -1, IsDpi: true), detailLines);
    }

    private static void ParseDpiOutput(string text, string errorText, int exit, out string code, out long upBytes, out long downBytes, out double time)
    {
        code = "NA";
        upBytes = 0;
        downBytes = 0;
        time = -1;

        var m = Regex.Match(text.Trim(), @"^(?<code>\d{3})\s+(?<up>\d+)\s+(?<down>\d+)\s+(?<time>[\d\.]+)$");
        if (m.Success)
        {
            code = m.Groups["code"].Value;
            long.TryParse(m.Groups["up"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out upBytes);
            long.TryParse(m.Groups["down"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out downBytes);
            double.TryParse(m.Groups["time"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out time);
        }
        else if (exit == 35 ||
                 errorText.Contains("not supported", StringComparison.OrdinalIgnoreCase) ||
                 errorText.Contains("unsupported", StringComparison.OrdinalIgnoreCase))
        {
            code = "UNSUP";
        }
        else if (!string.IsNullOrWhiteSpace(text) || !string.IsNullOrWhiteSpace(errorText))
        {
            code = "ERR";
        }
    }

    private static async Task<(string Output, string Error, int ExitCode)> RunCurlAsync(
        string curlPath, string[] args, CancellationToken ct)
    {
        var workDir = Path.GetDirectoryName(curlPath);
        if (string.IsNullOrEmpty(workDir) || !Directory.Exists(workDir))
        {
            workDir = ZapretService.FindZapretRoot();
        }

        var psi = new ProcessStartInfo
        {
            FileName = curlPath,
            WorkingDirectory = workDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var proc = new Process { StartInfo = psi };
        var sbOut = new StringBuilder();
        var sbErr = new StringBuilder();

        proc.OutputDataReceived += (s, e) => { if (e.Data != null) sbOut.AppendLine(e.Data); };
        proc.ErrorDataReceived += (s, e) => { if (e.Data != null) sbErr.AppendLine(e.Data); };

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        try
        {
            await proc.WaitForExitAsync(ct);
            return (sbOut.ToString().Trim(), sbErr.ToString().Trim(), proc.ExitCode);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(true); } catch { }
            throw;
        }
    }

    private static async Task<long> MeasurePingAsync(string host, int timeoutMs, CancellationToken ct)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, timeoutMs);
            return reply.Status == IPStatus.Success ? reply.RoundtripTime : -1;
        }
        catch
        {
            return -1;
        }
    }

    private static List<TargetConfig> LoadTargets(string root)
    {
        var targetsFile = Path.Combine(root, "utils", "targets.txt");
        var list = new List<TargetConfig>();

        if (File.Exists(targetsFile))
        {
            foreach (var line in File.ReadAllLines(targetsFile))
            {
                var m = Regex.Match(line, @"^\s*(\w[\w\s]*)\s*=\s*""(.+)""\s*$");
                if (m.Success)
                {
                    var name = m.Groups[1].Value.Trim();
                    var val = m.Groups[2].Value.Trim();
                    list.Add(ParseTargetValue(name, val));
                }
            }
        }

        if (list.Count == 0)
        {
            list.AddRange(new TargetConfig[]
            {
                new("DiscordMain",          "https://discord.com",              "discord.com"),
                new("DiscordGateway",       "https://gateway.discord.gg",       "gateway.discord.gg"),
                new("DiscordCDN",           "https://cdn.discordapp.com",       "cdn.discordapp.com"),
                new("DiscordUpdates",       "https://updates.discord.com",      "updates.discord.com"),
                new("YouTubeWeb",           "https://www.youtube.com",          "www.youtube.com"),
                new("YouTubeShort",         "https://youtu.be",                 "youtu.be"),
                new("YouTubeImage",         "https://i.ytimg.com",              "i.ytimg.com"),
                new("YouTubeVideoRedirect", "https://redirector.googlevideo.com", "redirector.googlevideo.com"),
                new("GoogleMain",           "https://www.google.com",           "www.google.com"),
                new("GoogleGstatic",        "https://www.gstatic.com",          "www.gstatic.com"),
                new("CloudflareWeb",        "https://www.cloudflare.com",       "www.cloudflare.com"),
                new("CloudflareCDN",        "https://cdnjs.cloudflare.com",     "cdnjs.cloudflare.com"),
                new("CloudflareDNS1111",    null,                               "1.1.1.1"),
                new("CloudflareDNS1001",    null,                               "1.0.0.1"),
                new("GoogleDNS8888",        null,                               "8.8.8.8"),
                new("GoogleDNS8844",        null,                               "8.8.4.4")
            });
        }
        return list;
    }

    private static TargetConfig ParseTargetValue(string name, string val)
    {
        if (val.StartsWith("PING:", StringComparison.OrdinalIgnoreCase))
        {
            var host = val.Substring(5).Trim();
            return new TargetConfig(name, null, host);
        }
        var pingHost = Regex.Replace(val, @"^https?://", "");
        pingHost = Regex.Replace(pingHost, @"/.*$", "");
        return new TargetConfig(name, val, pingHost);
    }

    private static Process? StartWinwsForPreset(
        string root, string preset, string gameFilterMode, IProgress<DiagnosticProgressEvent> progress)
    {
        PresetManager.EnsureUserListsExist();
        var winwsPath = ZapretService.GetWinwsExecutablePath(root);
        if (!File.Exists(winwsPath))
        {
            Log(progress, $"[ERROR] Исполняемый файл не найден: {winwsPath}", isError: true);
            return null;
        }
        var args = ZapretService.ParseArgumentsFromBatch(preset, gameFilterMode, forService: false);
        if (string.IsNullOrWhiteSpace(args))
        {
            Log(progress, $"[ERROR] Не удалось разобрать аргументы из '{preset}'", isError: true);
            return null;
        }
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = winwsPath,
                Arguments = args,
                WorkingDirectory = Path.Combine(root, "bin"),
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            var proc = new Process { StartInfo = psi };
            proc.Start();
            return proc;
        }
        catch (Exception ex)
        {
            Log(progress, $"[ERROR] Не удалось запустить winws2.exe: {ex.Message}", isError: true);
            return null;
        }
    }

    private static async Task<bool> WaitWinwsReadyAsync(Process proc, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 5000)
        {
            ct.ThrowIfCancellationRequested();
            if (proc.HasExited) return false;

            if (Process.GetProcessesByName("winws2").Length > 0 || Process.GetProcessesByName("winws").Length > 0)
            {
                await Task.Delay(300, ct);
                return !proc.HasExited;
            }
            await Task.Delay(200, ct);
        }
        return !proc.HasExited;
    }

    private static string? SaveReport(
        string root,
        DateTimeOffset startedAt,
        DiagnosticOptions options,
        string ipsetStatus,
        string youtubeWsMode,
        int targetCount,
        List<string> failedConfigs,
        List<(PresetResult Result, List<string> DetailLines)> allResults)
    {
        try
        {
            var resultsDir = Path.Combine(root, "utils", "test results");
            Directory.CreateDirectory(resultsDir);
            var reportFile = Path.Combine(resultsDir, $"test_results_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt");

            var lines = new List<string>
            {
                "=== ZAPRET TEST REPORT (ZapretMirrlyGUI v2.1.3) ===",
                $"Zapret     : {ZapretService.GetLocalZapretVersion()}",
                $"Started    : {startedAt.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)}",
                $"Test type  : {options.TestType}",
                $"IPSet      : {ipsetStatus}",
                $"YouTube WS : {youtubeWsMode}",
                $"Configs    : {allResults.Count} of {options.Presets.Count} tested",
                $"Targets    : {targetCount} per config",
                $"Windows    : {Environment.OSVersion}",
                ""
            };

            if (failedConfigs.Count > 0)
            {
                lines.Add("=== STRATEGIES THAT FAILED TO START ===");
                lines.AddRange(failedConfigs);
                lines.Add("");
            }

            foreach (var (res, details) in allResults)
            {
                lines.Add($"Config: {res.PresetName} (Type: {(res.IsDpi ? "dpi" : "standard")})");
                lines.AddRange(details);
                lines.Add("");
            }

            lines.Add("=== ANALYTICS ===");
            foreach (var (res, _) in allResults)
            {
                if (!res.IsDpi)
                {
                    lines.Add($"{res.PresetName,-36} : HTTP OK: {res.Ok,3}, ERR: {res.Fail,3}, UNSUP: {res.Unsup,3}, AvgPing: {(res.AvgPingMs >= 0 ? $"{res.AvgPingMs} ms" : "n/a")}");
                }
                else
                {
                    lines.Add($"{res.PresetName,-36} : OK: {res.Ok,3}, FAIL: {res.Fail,3}, UNSUP: {res.Unsup,3}, BLOCKED: {res.Blocked,3}");
                }
            }

            var best = allResults
                .Select(x => x.Result)
                .OrderByDescending(r => r.Ok)
                .ThenBy(r => r.Fail + r.Blocked)
                .ThenBy(r => r.AvgPingMs >= 0 ? r.AvgPingMs : long.MaxValue)
                .FirstOrDefault();

            lines.Add($"Best strategy: {best?.PresetName ?? "none"}");

            File.WriteAllLines(reportFile, lines, Encoding.UTF8);
            return reportFile;
        }
        catch
        {
            return null;
        }
    }

    private static void SwitchIpsetToAny(string listsDir)
    {
        var listFile = Path.Combine(listsDir, "ipset-all.txt");
        var backupFile = Path.Combine(listsDir, "ipset-all.test-backup.txt");
        if (File.Exists(listFile)) File.Copy(listFile, backupFile, overwrite: true);
        else File.WriteAllText(backupFile, "");
        File.WriteAllText(listFile, "");
    }

    private static void RestoreIpset(string listsDir)
    {
        var listFile = Path.Combine(listsDir, "ipset-all.txt");
        var backupFile = Path.Combine(listsDir, "ipset-all.test-backup.txt");
        if (File.Exists(backupFile)) File.Move(backupFile, listFile, overwrite: true);
    }

    private static string FindCurl(string root)
    {
        var bundled = Path.Combine(root, "bin", "curl.exe");
        return File.Exists(bundled) ? bundled : "curl.exe";
    }

    private static void Log(IProgress<DiagnosticProgressEvent> p, string msg, bool isError = false)
        => p.Report(new DiagnosticProgressEvent(DiagnosticEventType.Log, msg, isError));

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
