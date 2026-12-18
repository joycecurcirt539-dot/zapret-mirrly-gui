using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace ZapretMirrlyGUI.Services;

public enum SystemCheckStatus
{
    Pass,
    Warn,
    Fail
}

public record SystemCheckItem(
    string Id,
    string Title,
    SystemCheckStatus Status,
    string Summary,
    string Detail);

public static class SystemDiagnosticsService
{
    private static readonly string[] ConflictingBypassServices =
    {
        "GoodbyeDPI", "discordfix_zapret", "winws1", "winws2"
    };

    public static async Task<(List<SystemCheckItem> Checks, List<string> Logs)> RunAllChecksAsync()
    {
        return await Task.Run(() =>
        {
            var checks = new List<SystemCheckItem>();
            var logs = new List<string>();
            var root = ZapretService.FindZapretRoot();

            ServiceController[] allServices = Array.Empty<ServiceController>();
            try { allServices = ServiceController.GetServices(); } catch { }

            // 1. Zapret root & winws2.exe / lua
            var winws2Path = Path.Combine(root, "bin", "winws2.exe");
            var luaDir = Path.Combine(root, "lua");
            bool hasCore = File.Exists(winws2Path) && Directory.Exists(luaDir);
            checks.Add(new SystemCheckItem(
                "zapret_core",
                LocalizationService.T("Файлы ядра zapret2 (winws2.exe + lua)", "zapret2 core files (winws2.exe + lua)"),
                hasCore ? SystemCheckStatus.Pass : SystemCheckStatus.Fail,
                hasCore ? LocalizationService.T("Установлено", "Installed") : LocalizationService.T("Не найдено", "Not found"),
                hasCore ? LocalizationService.T($"Каталог: {root}", $"Directory: {root}") : LocalizationService.T($"Не найден winws2.exe или lua в {root}", $"winws2.exe or lua missing in {root}")));
            logs.Add(hasCore ? $"[PASS] winws2.exe + lua: {root}" : $"[FAIL] winws2.exe / lua missing in {root}");

            // 2. Cyrillic characters in path
            bool hasCyrillic = Regex.IsMatch(root, @"[\u0430-\u044F\u0410-\u042F\u0451\u0401]");
            checks.Add(new SystemCheckItem(
                "cyrillic_path",
                LocalizationService.T("Проверка пути на кириллицу", "Non-ASCII / Cyrillic path check"),
                hasCyrillic ? SystemCheckStatus.Warn : SystemCheckStatus.Pass,
                hasCyrillic ? LocalizationService.T("Есть кириллица", "Cyrillic chars") : LocalizationService.T("Путь чист", "Clean path"),
                hasCyrillic
                    ? LocalizationService.T($"Путь '{root}' содержит кириллицу — рекомендуется перенести в папку без кириллицы.", $"Path '{root}' contains Cyrillic characters — consider moving to an ASCII-only folder.")
                    : LocalizationService.T("Путь не содержит кириллических символов.", "Path contains no Cyrillic characters.")));
            logs.Add(hasCyrillic ? $"[WARN] Cyrillic path: {root}" : "[PASS] Path check passed.");

            // 3. OneDrive folder check
            string? oneDrive = Environment.GetEnvironmentVariable("OneDrive");
            bool inOneDrive = !string.IsNullOrWhiteSpace(oneDrive) &&
                              (root.TrimEnd('\\') + "\\").StartsWith(oneDrive.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            checks.Add(new SystemCheckItem(
                "onedrive",
                LocalizationService.T("Расположение вне папки OneDrive", "Outside OneDrive folder"),
                inOneDrive ? SystemCheckStatus.Fail : SystemCheckStatus.Pass,
                inOneDrive ? LocalizationService.T("Внутри OneDrive", "Inside OneDrive") : LocalizationService.T("Ок", "OK"),
                inOneDrive
                    ? LocalizationService.T("Zapret расположен внутри OneDrive, что может нарушать загрузку драйвера.", "Zapret is inside OneDrive, which may interfere with driver loading.")
                    : LocalizationService.T("Папка zapret не находится в OneDrive.", "zapret folder is not inside OneDrive.")));
            logs.Add(inOneDrive ? "[FAIL] Zapret is inside OneDrive." : "[PASS] OneDrive check passed.");

            // 4. WinDivert64.sys presence
            var binDir = Path.Combine(root, "bin");
            bool hasSys = Directory.Exists(binDir) && Directory.GetFiles(binDir, "*.sys").Length > 0;
            checks.Add(new SystemCheckItem(
                "windivert_sys",
                LocalizationService.T("Файл драйвера WinDivert64.sys", "WinDivert64.sys driver file"),
                hasSys ? SystemCheckStatus.Pass : SystemCheckStatus.Fail,
                hasSys ? LocalizationService.T("Найден", "Found") : LocalizationService.T("Отсутствует", "Missing"),
                hasSys
                    ? LocalizationService.T("Драйвер перехвата пакетов присутствует в папке bin.", "Packet capture driver is present in bin folder.")
                    : LocalizationService.T("Файл *.sys не найден в папке bin (возможно заблокирован антивирусом).", "*.sys driver file not found in bin (possibly quarantined by antivirus).")));
            logs.Add(hasSys ? "[PASS] WinDivert64.sys found." : "[FAIL] WinDivert64.sys missing in bin.");

            // 5. Base Filtering Engine (BFE)
            bool bfeRunning = Win32ServiceManager.GetServiceStatusName("BFE") == "RUNNING";
            checks.Add(new SystemCheckItem(
                "bfe",
                LocalizationService.T("Служба базовой фильтрации (BFE)", "Base Filtering Engine (BFE)"),
                bfeRunning ? SystemCheckStatus.Pass : SystemCheckStatus.Fail,
                bfeRunning ? LocalizationService.T("Запущена", "Running") : LocalizationService.T("Отключена", "Stopped"),
                bfeRunning
                    ? LocalizationService.T("BFE активна и готова к работе с WinDivert.", "BFE is active and ready for WinDivert.")
                    : LocalizationService.T("Служба BFE не запущена — запуск WinDivert невозможен.", "BFE service is not running — WinDivert cannot start.")));
            logs.Add(bfeRunning ? "[PASS] Base Filtering Engine (BFE) active." : "[FAIL] Base Filtering Engine is not running.");

            // 6. System Proxy check
            bool proxyEnabled = false;
            string proxyServer = "";
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
                if (key != null)
                {
                    var val = key.GetValue("ProxyEnable");
                    proxyEnabled = val != null && Convert.ToInt32(val) == 1;
                    proxyServer = key.GetValue("ProxyServer")?.ToString() ?? "";
                }
            }
            catch { }
            checks.Add(new SystemCheckItem(
                "system_proxy",
                LocalizationService.T("Системный прокси-сервер Windows", "Windows system proxy"),
                proxyEnabled ? SystemCheckStatus.Warn : SystemCheckStatus.Pass,
                proxyEnabled ? LocalizationService.T("Включен", "Enabled") : LocalizationService.T("Отключен", "Disabled"),
                proxyEnabled
                    ? LocalizationService.T($"Активен системный прокси: {proxyServer}. Убедитесь, что он не перехватывает трафик ошибочно.", $"System proxy enabled: {proxyServer}. Verify it does not intercept traffic unexpectedly.")
                    : LocalizationService.T("Системный прокси не используется.", "System proxy is disabled.")));
            logs.Add(proxyEnabled ? $"[WARN] System proxy enabled: {proxyServer}" : "[PASS] System proxy disabled.");

            // 7. TCP Timestamps
            bool timestampsEnabled = CheckTcpTimestamps();
            checks.Add(new SystemCheckItem(
                "tcp_timestamps",
                LocalizationService.T("Метки времени TCP (Timestamps)", "TCP Timestamps"),
                timestampsEnabled ? SystemCheckStatus.Pass : SystemCheckStatus.Warn,
                timestampsEnabled ? LocalizationService.T("Включены", "Enabled") : LocalizationService.T("Отключены", "Disabled"),
                timestampsEnabled
                    ? LocalizationService.T("TCP timestamps активны в сетевом стеке Windows.", "TCP timestamps are enabled in Windows TCP stack.")
                    : LocalizationService.T("TCP timestamps отключены. Нажмите «Устранить конфликты и драйвер» для включения.", "TCP timestamps disabled. Click 'Fix conflicts and driver' to enable.")));
            logs.Add(timestampsEnabled ? "[PASS] TCP timestamps enabled." : "[WARN] TCP timestamps disabled.");

            // 8. AdGuard (AdguardSvc.exe)
            bool adguardFound = Process.GetProcessesByName("AdguardSvc").Length > 0;
            checks.Add(new SystemCheckItem(
                "adguard",
                "AdGuard (AdguardSvc.exe)",
                adguardFound ? SystemCheckStatus.Fail : SystemCheckStatus.Pass,
                adguardFound ? LocalizationService.T("Обнаружен", "Detected") : LocalizationService.T("Не обнаружен", "Clear"),
                adguardFound
                    ? LocalizationService.T("Процесс AdguardSvc.exe может вызывать сбои Discord и WinDivert.", "AdguardSvc.exe may interfere with Discord and WinDivert.")
                    : LocalizationService.T("Конфликтующий процесс AdGuard не найден.", "No conflicting AdGuard process detected.")));
            logs.Add(adguardFound ? "[FAIL] AdguardSvc.exe detected." : "[PASS] AdGuard check passed.");

            // 9. Killer network services
            var killerServices = FindServicesMatching(allServices, name => name.Contains("Killer", StringComparison.OrdinalIgnoreCase));
            checks.Add(new SystemCheckItem(
                "killer",
                LocalizationService.T("Службы Killer Network", "Killer Network services"),
                killerServices.Count > 0 ? SystemCheckStatus.Fail : SystemCheckStatus.Pass,
                killerServices.Count > 0 ? LocalizationService.T("Конфликт", "Conflict") : LocalizationService.T("Чисто", "Clear"),
                killerServices.Count > 0
                    ? LocalizationService.T($"Обнаружены службы: {string.Join(", ", killerServices)}.", $"Detected services: {string.Join(", ", killerServices)}.")
                    : LocalizationService.T("Конфликтующие службы Killer не найдены.", "No conflicting Killer services found.")));
            logs.Add(killerServices.Count > 0 ? $"[FAIL] Killer services: {string.Join(", ", killerServices)}" : "[PASS] Killer check passed.");

            // 10. Intel Connectivity Network Service
            var intelServices = FindServicesMatching(allServices, name =>
                name.Contains("Intel", StringComparison.OrdinalIgnoreCase) &&
                name.Contains("Connectivity", StringComparison.OrdinalIgnoreCase) &&
                name.Contains("Network", StringComparison.OrdinalIgnoreCase));
            checks.Add(new SystemCheckItem(
                "intel_connectivity",
                "Intel Connectivity Network Service",
                intelServices.Count > 0 ? SystemCheckStatus.Fail : SystemCheckStatus.Pass,
                intelServices.Count > 0 ? LocalizationService.T("Конфликт", "Conflict") : LocalizationService.T("Чисто", "Clear"),
                intelServices.Count > 0
                    ? LocalizationService.T($"Обнаружены службы: {string.Join(", ", intelServices)}.", $"Detected services: {string.Join(", ", intelServices)}.")
                    : LocalizationService.T("Конфликтующие службы Intel Connectivity не найдены.", "No conflicting Intel Connectivity services found.")));
            logs.Add(intelServices.Count > 0 ? $"[FAIL] Intel Connectivity services: {string.Join(", ", intelServices)}" : "[PASS] Intel Connectivity check passed.");

            // 11. Check Point (TracSrvWrapper, EPWD)
            var checkpointServices = new[] { "TracSrvWrapper", "EPWD" }
                .Where(Win32ServiceManager.IsServiceInstalled)
                .ToList();
            checks.Add(new SystemCheckItem(
                "checkpoint",
                "Check Point (TracSrvWrapper / EPWD)",
                checkpointServices.Count > 0 ? SystemCheckStatus.Fail : SystemCheckStatus.Pass,
                checkpointServices.Count > 0 ? LocalizationService.T("Конфликт", "Conflict") : LocalizationService.T("Чисто", "Clear"),
                checkpointServices.Count > 0
                    ? LocalizationService.T($"Обнаружены службы Check Point: {string.Join(", ", checkpointServices)}.", $"Check Point services found: {string.Join(", ", checkpointServices)}.")
                    : LocalizationService.T("Службы Check Point не обнаружены.", "No Check Point services detected.")));
            logs.Add(checkpointServices.Count > 0 ? $"[FAIL] Check Point services: {string.Join(", ", checkpointServices)}" : "[PASS] Check Point check passed.");

            // 12. SmartByte
            var smartByteServices = FindServicesMatching(allServices, name => name.Contains("SmartByte", StringComparison.OrdinalIgnoreCase));
            checks.Add(new SystemCheckItem(
                "smartbyte",
                LocalizationService.T("Службы SmartByte", "SmartByte services"),
                smartByteServices.Count > 0 ? SystemCheckStatus.Fail : SystemCheckStatus.Pass,
                smartByteServices.Count > 0 ? LocalizationService.T("Конфликт", "Conflict") : LocalizationService.T("Чисто", "Clear"),
                smartByteServices.Count > 0
                    ? LocalizationService.T($"Обнаружены службы: {string.Join(", ", smartByteServices)}.", $"Detected services: {string.Join(", ", smartByteServices)}.")
                    : LocalizationService.T("Службы SmartByte не обнаружены.", "No SmartByte services found.")));
            logs.Add(smartByteServices.Count > 0 ? $"[FAIL] SmartByte services: {string.Join(", ", smartByteServices)}" : "[PASS] SmartByte check passed.");

            // 13. VPN services (VPN / HappService)
            var vpnServices = FindServicesMatching(allServices, name =>
                name.Contains("VPN", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("HappService", StringComparison.OrdinalIgnoreCase));
            checks.Add(new SystemCheckItem(
                "vpn_services",
                LocalizationService.T("Сторонние VPN-службы", "Third-party VPN services"),
                vpnServices.Count > 0 ? SystemCheckStatus.Warn : SystemCheckStatus.Pass,
                vpnServices.Count > 0 ? LocalizationService.T($"Найдено ({vpnServices.Count})", $"Found ({vpnServices.Count})") : LocalizationService.T("Не найдено", "None"),
                vpnServices.Count > 0
                    ? LocalizationService.T($"Найдены службы VPN: {string.Join(", ", vpnServices)}. Некоторые VPN конфликтуют с zapret.", $"VPN services detected: {string.Join(", ", vpnServices)}. Some VPNs conflict with zapret.")
                    : LocalizationService.T("Конфликтующие службы VPN не найдены.", "No conflicting VPN services found.")));
            logs.Add(vpnServices.Count > 0 ? $"[WARN] VPN services: {string.Join(", ", vpnServices)}" : "[PASS] VPN services check passed.");

            // 14. Secure DNS (DoH in Windows Dnscache)
            bool dohEnabled = CheckWindowsDohEnabled();
            checks.Add(new SystemCheckItem(
                "secure_dns",
                LocalizationService.T("Шифрованный DNS (DoH в Windows)", "Encrypted DNS (Windows DoH)"),
                dohEnabled ? SystemCheckStatus.Pass : SystemCheckStatus.Warn,
                dohEnabled ? LocalizationService.T("Настроен", "Enabled") : LocalizationService.T("Не настроен", "Not set"),
                dohEnabled
                    ? LocalizationService.T("Шифрование DNS (DoH) настроено в параметрах Windows.", "DNS over HTTPS (DoH) is configured in Windows settings.")
                    : LocalizationService.T("DoH в Windows не настроен — включите безопасный DNS в браузере или параметрах Windows.", "Windows DoH is not configured — enable secure DNS in Windows or your browser.")));
            logs.Add(dohEnabled ? "[PASS] Windows DoH configured." : "[WARN] Windows DoH not detected.");

            // 15. Hosts file check (youtube.com / youtu.be)
            bool hostsConflict = false;
            string hostsDetail = LocalizationService.T(
                "Файл hosts не содержит конфликтующих записей YouTube.",
                "hosts file contains no conflicting YouTube entries.");
            try
            {
                var hostsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
                if (File.Exists(hostsFile))
                {
                    var content = File.ReadAllText(hostsFile);
                    if (content.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
                        content.Contains("youtu.be", StringComparison.OrdinalIgnoreCase))
                    {
                        hostsConflict = true;
                        hostsDetail = LocalizationService.T(
                            "В hosts найдены записи youtube.com или youtu.be, которые могут блокировать доступ к YouTube.",
                            "youtube.com or youtu.be entries found in hosts; this can break YouTube access.");
                    }
                }
            }
            catch (Exception ex)
            {
                hostsDetail = LocalizationService.T($"Не удалось прочитать hosts: {ex.Message}", $"Could not read hosts: {ex.Message}");
            }
            checks.Add(new SystemCheckItem(
                "hosts_file",
                LocalizationService.T("Системный файл hosts (YouTube)", "System hosts file (YouTube)"),
                hostsConflict ? SystemCheckStatus.Warn : SystemCheckStatus.Pass,
                hostsConflict ? LocalizationService.T("Есть записи", "Has entries") : LocalizationService.T("Чист", "Clean"),
                hostsDetail));
            logs.Add(hostsConflict ? $"[WARN] {hostsDetail}" : "[PASS] hosts check passed.");

            // 16. WinDivert orphan & conflicting bypass services
            bool winwsActive = Process.GetProcessesByName("winws2").Length > 0 || Process.GetProcessesByName("winws").Length > 0;
            string wdState = Win32ServiceManager.GetServiceStatusName("WinDivert");
            string wd14State = Win32ServiceManager.GetServiceStatusName("WinDivert14");
            bool wdOrphan = !winwsActive && (wdState is "RUNNING" or "STOP_PENDING" || wd14State is "RUNNING" or "STOP_PENDING");
            var bypassConflicts = ConflictingBypassServices.Where(Win32ServiceManager.IsServiceInstalled).ToList();

            SystemCheckStatus conflictStatus = (wdOrphan || bypassConflicts.Count > 0)
                ? SystemCheckStatus.Fail
                : SystemCheckStatus.Pass;
            string conflictSummary = (wdOrphan || bypassConflicts.Count > 0)
                ? LocalizationService.T("Обнаружен конфликт", "Conflict detected")
                : LocalizationService.T("Чисто", "Clear");
            var conflictDetails = new List<string>();
            if (wdOrphan)
                conflictDetails.Add(LocalizationService.T($"WinDivert активен ({wdState}) без запущенного winws2.exe", $"WinDivert active ({wdState}) without running winws2.exe"));
            if (bypassConflicts.Count > 0)
                conflictDetails.Add(LocalizationService.T($"Конфликтующие службы: {string.Join(", ", bypassConflicts)}", $"Conflicting services: {string.Join(", ", bypassConflicts)}"));
            string conflictDetailText = conflictDetails.Count > 0
                ? string.Join("; ", conflictDetails)
                : LocalizationService.T("Зависших драйверов WinDivert и конфликтующих служб обхода не обнаружено.", "No orphan WinDivert drivers or conflicting bypass services detected.");

            checks.Add(new SystemCheckItem(
                "windivert_conflicts",
                LocalizationService.T("Драйвер WinDivert и сторонние обходы", "WinDivert driver & third-party bypasses"),
                conflictStatus,
                conflictSummary,
                conflictDetailText));
            logs.Add(conflictStatus == SystemCheckStatus.Pass ? "[PASS] No WinDivert conflicts detected." : $"[FAIL] {conflictDetailText}");

            var uwpReport = UnigramLoopbackService.Inspect();
            if (uwpReport.HasUnigram)
            {
                bool uwpOk = uwpReport.AllExempt;
                string blockedNames = string.Join(", ", uwpReport.Packages.Where(p => !p.Exempt).Select(p => p.PackageFamily));
                checks.Add(new SystemCheckItem(
                    "unigram_loopback",
                    LocalizationService.T("Пакет Unigram (UWP)", "Unigram package (UWP)"),
                    uwpOk ? SystemCheckStatus.Pass : SystemCheckStatus.Warn,
                    uwpOk ? LocalizationService.T("Доступ разрешён", "Loopback OK") : LocalizationService.T("Заблокирован AppContainer", "Blocked by AppContainer"),
                    uwpOk
                        ? LocalizationService.T($"Исключение AppContainer LoopbackExempt активно для Unigram ({uwpReport.Packages.Count}).", $"Windows AppContainer LoopbackExempt active for Unigram ({uwpReport.Packages.Count}).")
                        : LocalizationService.T($"Windows AppContainer блокирует локальный прокси для Unigram ({blockedNames}). Нажмите «Устранить конфликты и драйвер».", $"Windows AppContainer blocks local proxy for Unigram ({blockedNames}). Click Fix Conflicts below.")));
                logs.Add(uwpOk
                    ? $"[PASS] Unigram UWP LoopbackExempt enabled ({uwpReport.Packages.Count})."
                    : $"[WARN] Unigram UWP blocked by AppContainer: {blockedNames}");
            }

            return (checks, logs);
        });
    }

    public static Task<List<string>> FixConflictsAsync()
    {
        return Task.Run(() =>
        {
            var logs = new List<string>();

            // Enable TCP timestamps if missing
            if (!CheckTcpTimestamps())
            {
                ZapretService.EnableTcpTimestamps();
                logs.Add("[FIX] TCP Timestamps включены.");
            }

            // Remove conflicting bypass services (Flowseal v2.0.0 list)
            foreach (var svc in ConflictingBypassServices)
            {
                if (Win32ServiceManager.IsServiceInstalled(svc))
                {
                    bool removed = Win32ServiceManager.RemoveWin32Service(svc);
                    if (!removed)
                    {
                        ZapretService.ExecuteCommand("sc.exe", $"stop {svc}");
                        ZapretService.ExecuteCommand("sc.exe", $"delete {svc}");
                    }
                    logs.Add($"[FIX] Служба '{svc}' остановлена и удалена.");
                }
            }

            // Remove orphan WinDivert if winws2/winws are not running
            bool winwsActive = Process.GetProcessesByName("winws2").Length > 0 || Process.GetProcessesByName("winws").Length > 0;
            if (!winwsActive)
            {
                foreach (var wd in new[] { "WinDivert", "WinDivert14" })
                {
                    if (Win32ServiceManager.IsServiceInstalled(wd))
                    {
                        Win32ServiceManager.RemoveWin32Service(wd);
                        ZapretService.ExecuteCommand("sc.exe", $"stop {wd}");
                        ZapretService.ExecuteCommand("sc.exe", $"delete {wd}");
                        logs.Add($"[FIX] Драйвер '{wd}' выгружен.");
                    }
                }
            }

            // Grant AppContainer loopback exemption if Unigram UWP is installed and blocked
            var uwpReport = UnigramLoopbackService.Inspect();
            if (uwpReport.NeedsExemption)
            {
                bool fixedUwp = UnigramLoopbackService.EnsureLoopbackExempt(out var uwpDetail);
                logs.Add(fixedUwp ? $"[FIX] {uwpDetail}" : $"[WARN] {uwpDetail}");
            }

            if (logs.Count == 0)
            {
                logs.Add("[INFO] Активных конфликтов для автоматического исправления не найдено.");
            }

            return logs;
        });
    }

    public static Task<List<string>> ClearAllDiscordCachesAsync()
    {
        return Task.Run(() =>
        {
            var logs = new List<string>();
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var targets = new[]
            {
                (Process: "Discord", Name: "Discord", Dir: Path.Combine(appData, "discord")),
                (Process: "DiscordPTB", Name: "Discord PTB", Dir: Path.Combine(appData, "discordptb")),
                (Process: "DiscordCanary", Name: "Discord Canary", Dir: Path.Combine(appData, "discordcanary")),
                (Process: "DiscordDevelopment", Name: "Discord Development", Dir: Path.Combine(appData, "discorddevelopment"))
            };

            bool anyFound = false;
            foreach (var item in targets)
            {
                if (!Directory.Exists(item.Dir)) continue;
                anyFound = true;

                foreach (var proc in Process.GetProcessesByName(item.Process))
                {
                    try
                    {
                        proc.Kill(true);
                        logs.Add($"[INFO] Процесс {item.Name} завершен.");
                    }
                    catch { }
                }

                foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache" })
                {
                    var path = Path.Combine(item.Dir, sub);
                    if (!Directory.Exists(path)) continue;
                    try
                    {
                        Directory.Delete(path, true);
                        logs.Add($"[FIX] Удалено: {item.Name}\\{sub}");
                    }
                    catch (Exception ex)
                    {
                        logs.Add($"[WARN] Не удалось удалить {item.Name}\\{sub}: {ex.Message}");
                    }
                }
            }

            if (!anyFound)
            {
                logs.Add("[INFO] Установки Discord (Stable / PTB / Canary / Development) не найдены.");
            }

            return logs;
        });
    }

    private static List<string> FindServicesMatching(ServiceController[] services, Func<string, bool> predicate)
    {
        var matches = new List<string>();
        foreach (var svc in services)
        {
            try
            {
                if (predicate(svc.ServiceName) || predicate(svc.DisplayName))
                {
                    matches.Add(svc.ServiceName);
                }
            }
            catch { }
        }
        return matches.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool CheckTcpTimestamps()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services\Tcpip\Parameters");
            if (key != null)
            {
                var val = key.GetValue("Tcp1323Opts");
                if (val != null)
                {
                    int opts = Convert.ToInt32(val);
                    if (opts == 1 || opts == 3) return true;
                }
            }
        }
        catch { }

        try
        {
            var output = ZapretService.ExecuteCommand("netsh.exe", "interface tcp show global");
            return output.Contains("timestamps", StringComparison.OrdinalIgnoreCase) &&
                   output.Contains("enabled", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool CheckWindowsDohEnabled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services\Dnscache\InterfaceSpecificParameters");
            if (key == null) return false;
            foreach (var subkeyName in key.GetSubKeyNames())
            {
                using var subkey = key.OpenSubKey(subkeyName);
                var val = subkey?.GetValue("DohFlags");
                if (val != null && Convert.ToInt32(val) > 0)
                    return true;
            }
        }
        catch { }
        return false;
    }
}
