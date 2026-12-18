using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ZapretMirrlyGUI.Services;

public record GameFilterConfig(string Mode, string TcpRange, string UdpRange);

public record ActiveFakesInfo(
    string CurrentDiscordFake,
    string CurrentGameFake,
    List<string> AvailableFakes);

public static class PresetManager
{
    public static readonly string[] YoutubeWsModes = { "disabled", "ws-fake", "ws-disorder", "ws-disorder2" };

    /// <summary>
    /// Ensures system and user list files exist in zapret/lists to prevent winws2.exe startup errors.
    /// </summary>
    public static void EnsureUserListsExist()
    {
        try
        {
            var listsDir = ZapretService.FindListsDirectory();
            Directory.CreateDirectory(listsDir);

            var ipsetExc = Path.Combine(listsDir, "ipset-exclude.txt");
            if (!File.Exists(ipsetExc))
                ListFileHelper.WriteNormalizedText(ipsetExc, "203.0.113.113/32");

            var listExc = Path.Combine(listsDir, "list-exclude.txt");
            if (!File.Exists(listExc))
                ListFileHelper.WriteNormalizedText(listExc, "domain.example.abc");

            var ipsetExcUser = Path.Combine(listsDir, "ipset-exclude-user.txt");
            if (!File.Exists(ipsetExcUser))
                ListFileHelper.WriteNormalizedText(ipsetExcUser, "203.0.113.113/32");

            var listGenUser = Path.Combine(listsDir, "list-general-user.txt");
            if (!File.Exists(listGenUser))
                ListFileHelper.WriteNormalizedText(listGenUser, "# Never leave this file empty\ndomain.example.abc");

            var listExcUser = Path.Combine(listsDir, "list-exclude-user.txt");
            if (!File.Exists(listExcUser))
                ListFileHelper.WriteNormalizedText(listExcUser, "domain.example.abc");

            var root = ZapretService.FindZapretRoot();
            var serviceBatPath = Path.Combine(root, "service.bat");
            var winws2Path = Path.Combine(root, "bin", "winws2.exe");
            if (!File.Exists(serviceBatPath) || !File.Exists(winws2Path))
            {
                AssetsExtractor.ExtractEverythingIfNeeded(force: true);
            }
        }
        catch { }
    }

    // ── Game Filter (Flowseal v2.0.0 multi-line utils/game_filter.enabled) ───

    public static GameFilterConfig GetGameFilterConfig()
    {
        var root = ZapretService.FindZapretRoot();
        var file = Path.Combine(root, "utils", "game_filter.enabled");
        string mode = "disabled";
        string tcpRange = "1024-65535";
        string udpRange = "1024-65535";

        if (!File.Exists(file))
            return new GameFilterConfig(mode, tcpRange, udpRange);

        try
        {
            var lines = File.ReadAllLines(file, Encoding.UTF8);
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (string.IsNullOrEmpty(line)) continue;

                int eq = line.IndexOf('=');
                if (eq > 0)
                {
                    var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    var val = line.Substring(eq + 1).Trim();
                    switch (key)
                    {
                        case "mode":
                            if (val.Equals("all", StringComparison.OrdinalIgnoreCase) ||
                                val.Equals("tcp", StringComparison.OrdinalIgnoreCase) ||
                                val.Equals("udp", StringComparison.OrdinalIgnoreCase))
                                mode = val.ToLowerInvariant();
                            else
                                mode = "disabled";
                            break;
                        case "tcp":
                            if (TryValidatePortRanges(val, out var cleanTcp))
                                tcpRange = cleanTcp;
                            break;
                        case "udp":
                            if (TryValidatePortRanges(val, out var cleanUdp))
                                udpRange = cleanUdp;
                            break;
                    }
                }
                else
                {
                    // Legacy single-word format migration
                    var lower = line.ToLowerInvariant();
                    if (lower is "all" or "tcp" or "udp")
                        mode = lower;
                }
            }
        }
        catch { }

        return new GameFilterConfig(mode, tcpRange, udpRange);
    }

    public static void SaveGameFilterConfig(GameFilterConfig config)
    {
        var root = ZapretService.FindZapretRoot();
        var utilsDir = Path.Combine(root, "utils");
        Directory.CreateDirectory(utilsDir);
        var file = Path.Combine(utilsDir, "game_filter.enabled");

        string mode = (config.Mode ?? "disabled").Trim().ToLowerInvariant();
        if (mode is not ("all" or "tcp" or "udp")) mode = "disabled";

        string tcp = TryValidatePortRanges(config.TcpRange, out var validTcp) ? validTcp : "1024-65535";
        string udp = TryValidatePortRanges(config.UdpRange, out var validUdp) ? validUdp : "1024-65535";

        var content = $"mode={mode}\r\ntcp={tcp}\r\nudp={udp}\r\n";
        File.WriteAllText(file, content, Encoding.UTF8);
    }

    public static bool TryValidatePortRanges(string? input, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(input)) return false;
        var clean = Regex.Replace(input, @"\s+", "");
        var parts = clean.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        foreach (var part in parts)
        {
            var m = Regex.Match(part, @"^(\d+)(?:-(\d+))?$");
            if (!m.Success) return false;
            if (!int.TryParse(m.Groups[1].Value, out int start) || start < 1 || start > 65535)
                return false;
            if (m.Groups[2].Success)
            {
                if (!int.TryParse(m.Groups[2].Value, out int end) || end < 1 || end > 65535 || start > end)
                    return false;
            }
        }

        normalized = string.Join(",", parts);
        return true;
    }

    // ── YouTube WS Mode (Flowseal v2.0.0 utils/youtube_ws.enabled) ───────────

    public static string GetYoutubeWsMode()
    {
        var root = ZapretService.FindZapretRoot();
        var file = Path.Combine(root, "utils", "youtube_ws.enabled");

        // Flowseal v2.0.0 defaults to ws-disorder when youtube_ws.enabled does not exist.
        if (!File.Exists(file))
            return "ws-disorder";

        try
        {
            foreach (var raw in File.ReadAllLines(file, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.StartsWith("mode=", StringComparison.OrdinalIgnoreCase))
                {
                    var val = line.Substring(5).Trim().ToLowerInvariant();
                    if (YoutubeWsModes.Contains(val))
                        return val;
                }
            }
        }
        catch { }

        return "disabled";
    }

    public static void SaveYoutubeWsMode(string mode)
    {
        var normalized = (mode ?? "ws-disorder").Trim().ToLowerInvariant();
        if (!YoutubeWsModes.Contains(normalized))
            normalized = "ws-disorder";

        var root = ZapretService.FindZapretRoot();
        var utilsDir = Path.Combine(root, "utils");
        Directory.CreateDirectory(utilsDir);
        var file = Path.Combine(utilsDir, "youtube_ws.enabled");
        File.WriteAllText(file, $"mode={normalized}\r\n", Encoding.UTF8);
    }

    private static (string Options, string Profile) BuildYoutubeWsVars(string mode, string luaPrefix)
    {
        if (string.Equals(mode, "disabled", StringComparison.OrdinalIgnoreCase))
            return ("", "");

        string actions;
        string extra = "";

        switch (mode.ToLowerInvariant())
        {
            case "ws-fake":
                actions = "--lua-desync=fake:blob=gz:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero";
                extra = " --blob=gz:0x00000000";
                break;
            case "ws-disorder2":
                actions = "--lua-desync=multidisorder:pos=1,sld+2,midsld+2,endhost-3:ip_id=zero";
                break;
            default: // ws-disorder
                actions = "--lua-desync=multidisorder:pos=1,midsld-1:ip_id=zero";
                break;
        }

        string options = $"--wf-tcp-empty=1 --ipcache-hostname=1 --lua-init=@\"{luaPrefix}wssize-compensate.lua\" --lua-init=@\"{luaPrefix}wssize-retry.lua\"{extra}";
        string profile = $"--name=GooglevideoWS --filter-tcp=443 --hostlist-domains=googlevideo.com --payload=all --in-range=-s1 --lua-desync=wssize_first_retry --lua-desync=wssize_compensate --in-range=x --lua-desync=wssize:wsize=1:scale=1 --payload=tls_client_hello {actions} --new";

        return (options, profile);
    }

    // ── IPSet Filter Mode ────────────────────────────────────────────────────

    public static string GetIpsetStatus()
    {
        var listsDir = ZapretService.FindListsDirectory();
        var listFile = Path.Combine(listsDir, "ipset-all.txt");
        if (!File.Exists(listFile)) return "none";

        try
        {
            var raw = File.ReadAllText(listFile, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(raw)) return "any";
            if (raw.Contains("203.0.113.113/32", StringComparison.OrdinalIgnoreCase)) return "none";
            return "loaded";
        }
        catch
        {
            return "none";
        }
    }

    public static bool SetIpsetMode(string targetMode)
    {
        var listsDir = ZapretService.FindListsDirectory();
        Directory.CreateDirectory(listsDir);
        var listFile = Path.Combine(listsDir, "ipset-all.txt");
        var backupFile = listFile + ".backup";

        string currentMode = GetIpsetStatus();
        if (string.Equals(currentMode, targetMode, StringComparison.OrdinalIgnoreCase))
            return true;

        try
        {
            if (currentMode == "loaded" && File.Exists(listFile))
            {
                File.Copy(listFile, backupFile, overwrite: true);
            }

            if (targetMode == "none")
            {
                ListFileHelper.WriteNormalizedText(listFile, "203.0.113.113/32");
                ServiceStagingManager.SyncListsIfServiceInstalled();
                return true;
            }
            if (targetMode == "any")
            {
                ListFileHelper.WriteNormalizedText(listFile, "");
                ServiceStagingManager.SyncListsIfServiceInstalled();
                return true;
            }
            if (targetMode == "loaded")
            {
                if (File.Exists(backupFile))
                {
                    File.Copy(backupFile, listFile, overwrite: true);
                    ListFileHelper.RepairFileIfCorrupted(listFile);
                    ServiceStagingManager.SyncListsIfServiceInstalled();
                    return true;
                }
                return false;
            }
        }
        catch { }

        return false;
    }

    // ── Replace Active Fakes (Flowseal v2.0.0) ───────────────────────────────

    public static ActiveFakesInfo GetActiveFakesInfo()
    {
        var binDir = Path.Combine(ZapretService.FindZapretRoot(), "bin");
        var available = new List<string>();
        string currentDiscord = "(не найден)";
        string currentGame = "(не найден)";

        if (!Directory.Exists(binDir))
            return new ActiveFakesInfo(currentDiscord, currentGame, available);

        try
        {
            string? discordHash = ComputeSha256Hex(Path.Combine(binDir, "ACTIVE_DISCORD_UDP.bin"));
            string? gameHash = ComputeSha256Hex(Path.Combine(binDir, "ACTIVE_GAME_UDP.bin"));

            var binFiles = Directory.GetFiles(binDir, "*.bin")
                .Select(Path.GetFileName)
                .Where(n => n != null && !n.StartsWith("ACTIVE_", StringComparison.OrdinalIgnoreCase))
                .Select(n => n!)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var file in binFiles)
            {
                var baseName = Path.GetFileNameWithoutExtension(file);
                available.Add(baseName);

                var hash = ComputeSha256Hex(Path.Combine(binDir, file));
                if (hash != null)
                {
                    if (discordHash != null && string.Equals(hash, discordHash, StringComparison.OrdinalIgnoreCase))
                        currentDiscord = baseName;
                    if (gameHash != null && string.Equals(hash, gameHash, StringComparison.OrdinalIgnoreCase))
                        currentGame = baseName;
                }
            }
        }
        catch { }

        return new ActiveFakesInfo(currentDiscord, currentGame, available);
    }

    public static bool ReplaceActiveFake(bool isDiscordUdp, string sourceFakeBaseName)
    {
        if (string.IsNullOrWhiteSpace(sourceFakeBaseName)) return false;

        var binDir = Path.Combine(ZapretService.FindZapretRoot(), "bin");
        var src = Path.Combine(binDir, sourceFakeBaseName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)
            ? sourceFakeBaseName
            : sourceFakeBaseName + ".bin");
        var dst = Path.Combine(binDir, isDiscordUdp ? "ACTIVE_DISCORD_UDP.bin" : "ACTIVE_GAME_UDP.bin");

        if (!File.Exists(src)) return false;

        try
        {
            File.Copy(src, dst, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? ComputeSha256Hex(string filePath)
    {
        if (!File.Exists(filePath)) return null;
        try
        {
            using var stream = File.OpenRead(filePath);
            var hash = SHA256.HashData(stream);
            return Convert.ToHexString(hash);
        }
        catch
        {
            return null;
        }
    }

    // ── Preset Enumeration & Natural Sorting ─────────────────────────────────

    private static int GetPresetSortOrder(string filename, out int numericVal)
    {
        numericVal = int.MaxValue;

        var matchAlt = Regex.Match(filename, @"^general\s*\(ALT(\d+)?\)\.bat$", RegexOptions.IgnoreCase);
        if (matchAlt.Success)
        {
            var numStr = matchAlt.Groups[1].Value;
            numericVal = string.IsNullOrEmpty(numStr) ? 1 : int.Parse(numStr);
            return 1;
        }

        var matchExp = Regex.Match(filename, @"^general\s*\(EXP(\d+)?\)\.bat$", RegexOptions.IgnoreCase);
        if (matchExp.Success)
        {
            var numStr = matchExp.Groups[1].Value;
            numericVal = string.IsNullOrEmpty(numStr) ? 1 : int.Parse(numStr);
            return 2;
        }

        if (filename.Equals("general (FAKE TLS AUTO).bat", StringComparison.OrdinalIgnoreCase))
            return 3;

        var matchFakeTls = Regex.Match(filename, @"^general\s*\(FAKE\s*TLS\s*AUTO\s*ALT(\d+)?\)\.bat$", RegexOptions.IgnoreCase);
        if (matchFakeTls.Success)
        {
            var numStr = matchFakeTls.Groups[1].Value;
            numericVal = string.IsNullOrEmpty(numStr) ? 1 : int.Parse(numStr);
            return 4;
        }

        if (filename.Equals("general (SIMPLE FAKE).bat", StringComparison.OrdinalIgnoreCase))
            return 5;

        var matchSimpleFake = Regex.Match(filename, @"^general\s*\(SIMPLE\s*FAKE\s*ALT(\d+)?\)\.bat$", RegexOptions.IgnoreCase);
        if (matchSimpleFake.Success)
        {
            var numStr = matchSimpleFake.Groups[1].Value;
            numericVal = string.IsNullOrEmpty(numStr) ? 1 : int.Parse(numStr);
            return 6;
        }

        if (filename.Equals("general.bat", StringComparison.OrdinalIgnoreCase))
            return int.MaxValue - 3;

        return int.MaxValue - 1;
    }

    public static List<string> GetAvailablePresets()
    {
        EnsureUserListsExist();

        var root = ZapretService.FindZapretRoot();
        if (!Directory.Exists(root)) return new List<string>();

        return Directory.GetFiles(root, "*.bat")
            .Select(Path.GetFileName)
            .Where(f => f != null && !f.StartsWith("service", StringComparison.OrdinalIgnoreCase))
            .Select(f => f!)
            .OrderBy(f =>
            {
                int group = GetPresetSortOrder(f, out int num);
                return (group, num, f.ToLowerInvariant());
            })
            .ToList();
    }

    // ── Flowseal v2.0.0 winws2.exe Batch Parser ──────────────────────────────

    public static string ParsePresetArguments(string batchFilename, bool forService = false)
    {
        EnsureUserListsExist();

        var root = ZapretService.FindZapretRoot();
        var batchPath = Path.Combine(root, batchFilename);
        if (!File.Exists(batchPath)) return "";

        try
        {
            var lines = File.ReadAllLines(batchPath, Encoding.UTF8);
            var sb = new StringBuilder();
            bool capture = false;

            string binPrefix = forService ? @".\" : Path.Combine(root, "bin") + @"\";
            string listsPrefix = forService ? @"..\lists\" : ZapretService.FindListsDirectory().TrimEnd('\\', '/') + @"\";
            string luaPrefix = forService ? @"..\lua\" : Path.Combine(root, "lua") + @"\";

            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();

                if (!capture)
                {
                    if (line.StartsWith("rem ", StringComparison.OrdinalIgnoreCase) ||
                        line.Equals("rem", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("::") ||
                        line.StartsWith("@echo", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("chcp", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("call ", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    // Support Flowseal v2 winws2.exe (primary) and fallback winws.exe for custom v1 folders
                    int idx = line.IndexOf("winws2.exe", StringComparison.OrdinalIgnoreCase);
                    int tokenLen = 10;
                    if (idx < 0)
                    {
                        idx = line.IndexOf("winws.exe", StringComparison.OrdinalIgnoreCase);
                        tokenLen = 9;
                    }

                    if (idx >= 0)
                    {
                        capture = true;
                        line = line.Substring(idx + tokenLen).Trim();
                        if (line.StartsWith("\""))
                        {
                            line = line.Substring(1).Trim();
                        }
                    }
                }

                if (capture)
                {
                    // Flowseal v2.0.0 .bat files insert blank lines between ^-continued blocks.
                    // Keep capturing across blank lines!
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    bool hasContinuation = line.EndsWith("^");
                    if (hasContinuation)
                    {
                        line = line.Substring(0, line.Length - 1).Trim();
                    }

                    if (!string.IsNullOrEmpty(line))
                    {
                        sb.Append(' ').Append(line);
                    }

                    if (!hasContinuation)
                    {
                        break;
                    }
                }
            }

            var result = sb.ToString().Trim();
            if (string.IsNullOrEmpty(result)) return "";

            result = Regex.Replace(result, @"%~dp0bin\\", binPrefix, RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"%~dp0lists\\", listsPrefix, RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"%~dp0lua\\", luaPrefix, RegexOptions.IgnoreCase);
            string rootPrefix = forService ? @"..\" : root + @"\";
            result = Regex.Replace(result, @"%~dp0", rootPrefix, RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"%BIN%", binPrefix, RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"%LISTS%", listsPrefix, RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"%LISTS_DIR%", listsPrefix, RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"%LUA%", luaPrefix, RegexOptions.IgnoreCase);
            result = result.Replace("^", "");

            return result.Trim();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PRESET ERROR] Не удалось распарсить пресет {batchFilename}: {ex.Message}");
            return "";
        }
    }

    public static string BuildFinalWinwsArguments(string batchFilename, string? gameFilterModeOverride = null, bool forService = false)
    {
        var baseArgs = ParsePresetArguments(batchFilename, forService);
        if (string.IsNullOrWhiteSpace(baseArgs)) return "";

        var gf = GetGameFilterConfig();
        string effectiveMode = string.IsNullOrWhiteSpace(gameFilterModeOverride)
            ? gf.Mode
            : gameFilterModeOverride.Trim().ToLowerInvariant();

        string gameFilter = "12";
        string gameFilterTcp = "12";
        string gameFilterUdp = "12";

        if (effectiveMode == "all")
        {
            gameFilter = gf.TcpRange;
            gameFilterTcp = gf.TcpRange;
            gameFilterUdp = gf.UdpRange;
        }
        else if (effectiveMode == "tcp")
        {
            gameFilter = gf.TcpRange;
            gameFilterTcp = gf.TcpRange;
            gameFilterUdp = "12";
        }
        else if (effectiveMode == "udp")
        {
            gameFilter = gf.UdpRange;
            gameFilterTcp = "12";
            gameFilterUdp = gf.UdpRange;
        }

        var root = ZapretService.FindZapretRoot();
        string luaPrefix = forService ? @"..\lua\" : Path.Combine(root, "lua") + @"\";
        string ytMode = GetYoutubeWsMode();
        var (ytOptions, ytProfile) = BuildYoutubeWsVars(ytMode, luaPrefix);

        baseArgs = Regex.Replace(baseArgs, @"%%?GameFilterTCP%%?", gameFilterTcp, RegexOptions.IgnoreCase);
        baseArgs = Regex.Replace(baseArgs, @"%%?GameFilterUDP%%?", gameFilterUdp, RegexOptions.IgnoreCase);
        baseArgs = Regex.Replace(baseArgs, @"%%?GameFilter%%?", gameFilter, RegexOptions.IgnoreCase);
        baseArgs = Regex.Replace(baseArgs, @"%%?YoutubeWSOptions%%?", ytOptions, RegexOptions.IgnoreCase);
        baseArgs = Regex.Replace(baseArgs, @"%%?YoutubeWSProfile%%?", ytProfile, RegexOptions.IgnoreCase);

        // Collapse duplicate spaces left when YoutubeWSOptions / YoutubeWSProfile are empty
        baseArgs = Regex.Replace(baseArgs, @"\s{2,}", " ").Trim();

        var argsBuilder = new StringBuilder();
        if (forService)
        {
            argsBuilder.Append("--chdir ");
        }
        argsBuilder.Append(baseArgs);

        var settings = SettingsManager.Instance;
        if (settings.AutoHostlist)
        {
            var listsDir = ZapretService.FindListsDirectory();
            var autoListFile = Path.Combine(listsDir, "autohostlist.txt");
            try
            {
                Directory.CreateDirectory(listsDir);
                if (!File.Exists(autoListFile))
                    File.WriteAllText(autoListFile, "", Encoding.UTF8);
            }
            catch { }

            string listsPrefix = forService ? @"..\lists\" : listsDir.TrimEnd('\\', '/') + @"\";
            string autoArgPath = listsPrefix + "autohostlist.txt";
            argsBuilder.Append($" --new --name=\"AutoHostlist TCP\" --filter-tcp=80,443 --hostlist-auto=\"{autoArgPath}\" --payload=tls_client_hello,http_req --lua-desync=multisplit:pos=1:seqovl=568:seqovl_pattern=tls_4pda");
            argsBuilder.Append($" --new --name=\"AutoHostlist UDP\" --filter-udp=443 --hostlist-auto=\"{autoArgPath}\" --payload=quic_initial --lua-desync=fake:blob=quic_google:repeats=6");
        }

        if (!string.IsNullOrWhiteSpace(settings.BindInterface) &&
            !string.Equals(settings.BindInterface, "default", StringComparison.OrdinalIgnoreCase))
        {
            int? ifaceIndex = ResolveNetworkInterfaceIndex(settings.BindInterface);
            if (ifaceIndex.HasValue && ifaceIndex.Value > 0)
            {
                argsBuilder.Append($" --wf-iface={ifaceIndex.Value}");
            }
        }

        if (!string.IsNullOrWhiteSpace(settings.CustomWinwsArgs))
        {
            argsBuilder.Append(' ').Append(settings.CustomWinwsArgs.Trim());
        }

        return argsBuilder.ToString().Trim();
    }

    public static int? ResolveNetworkInterfaceIndex(string interfaceName)
    {
        if (string.IsNullOrWhiteSpace(interfaceName)) return null;
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (!string.Equals(ni.Name, interfaceName, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ni.Description, interfaceName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var props = ni.GetIPProperties();
                try
                {
                    var v4 = props.GetIPv4Properties();
                    if (v4 != null && v4.Index > 0) return v4.Index;
                }
                catch { }

                try
                {
                    var v6 = props.GetIPv6Properties();
                    if (v6 != null && v6.Index > 0) return v6.Index;
                }
                catch { }
            }
        }
        catch { }

        return null;
    }
}
