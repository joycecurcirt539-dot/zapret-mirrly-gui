using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ZapretMirrlyGUI.Services;

public static class ZapretService
{
    private const string PinnedFlowsealCommit = "7c8937de28e0cf6534e565f2ee3820450018e7f0";
    private const string ExpectedIpsetSha256 = "3CC04A2921AB490134C68B6609612F49CA7F69524AD3DDD4C144AFC6C3E6CA59";
    private const string ExpectedHostsSha256 = "F0AD6AF666C8642003E2C5F4F9B181E99BE95DCF15693572ECCEE4D39A3A86C0";

    private static Process? _runningProcess;
    private static string _activePreset = "";
    private static string? _activeGameFilterMode;
    private static readonly Queue<string> _logHistory = new();
    private const int MaxLogHistory = 2000;

    public sealed record ListApplyResult(bool LocalRestarted, bool ServiceSynced, bool ServiceRestarted, string? Error);

    public static event Action<string>? OnLogReceived;
    public static event Action<bool>? OnStatusChanged;

    public static bool IsRunning => _runningProcess != null && !_runningProcess.HasExited;
    public static bool IsDiagnosticsRunning { get; set; } = false;

    private static string RunElevated(string fileName, string arguments, int timeoutMs = 15000)
    {
        var tmpOut = Path.GetTempFileName();
        try
        {
            string cmdArgs;
            if (string.Equals(fileName, "cmd.exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "cmd", StringComparison.OrdinalIgnoreCase))
            {
                var inner = arguments.Trim();
                if (inner.StartsWith("/c ", StringComparison.OrdinalIgnoreCase))
                    inner = inner.Substring(3).Trim();
                cmdArgs = $"/c ({inner}) > \"{tmpOut}\" 2>&1";
            }
            else
            {
                cmdArgs = $"/c (\"{fileName}\" {arguments}) > \"{tmpOut}\" 2>&1";
            }

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = cmdArgs,
                Verb = "runas",
                UseShellExecute = true,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var proc = Process.Start(psi);
            if (proc == null) return "[ERROR] Не удалось запустить процесс";
            proc.WaitForExit(timeoutMs);
            if (File.Exists(tmpOut))
                return File.ReadAllText(tmpOut, Encoding.UTF8).Trim();
            return "";
        }
        catch (Exception ex)
        {
            return $"[ERROR] {ex.Message}";
        }
        finally
        {
            try { File.Delete(tmpOut); } catch { }
        }
    }

    public static string FindZapretRoot()
    {
        if (!SettingsManager.Instance.UseAutoPaths)
        {
            var customRoot = SettingsManager.Instance.CustomZapretRoot;
            if (!string.IsNullOrWhiteSpace(customRoot) && Directory.Exists(customRoot))
            {
                return customRoot;
            }
        }

        var exePath = Environment.ProcessPath;
        var exeDir = string.IsNullOrEmpty(exePath) ? AppContext.BaseDirectory : Path.GetDirectoryName(exePath);

        if (!string.IsNullOrEmpty(exeDir))
        {
            var localCandidate = Path.Combine(exeDir, "zapret");
            if (Directory.Exists(localCandidate))
            {
                return localCandidate;
            }
        }

        var current = exeDir;
        while (!string.IsNullOrEmpty(current))
        {
            var candidate = Path.Combine(current, "zapret");
            if (Directory.Exists(candidate))
                return candidate;
            var parent = Directory.GetParent(current)?.FullName;
            if (parent == current) break;
            current = parent;
        }

        var appDataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapretMirrlyGUI", "zapret");
        if (Directory.Exists(appDataPath))
        {
            return appDataPath;
        }

        var fallback = exeDir ?? AppContext.BaseDirectory;
        return Path.Combine(fallback, "zapret");
    }

    public static string FindListsDirectory()
    {
        if (!SettingsManager.Instance.UseAutoPaths)
        {
            var custom = SettingsManager.Instance.CustomListsPath;
            if (!string.IsNullOrWhiteSpace(custom) && Directory.Exists(custom))
            {
                return custom;
            }
        }
        return Path.Combine(FindZapretRoot(), "lists");
    }

    public static string GetWinwsExecutablePath(string? rootOverride = null)
    {
        var root = rootOverride ?? FindZapretRoot();
        var winws2 = Path.Combine(root, "bin", "winws2.exe");
        if (File.Exists(winws2)) return winws2;
        var winws1 = Path.Combine(root, "bin", "winws.exe");
        return File.Exists(winws1) ? winws1 : winws2;
    }

    public static string GetLocalZapretVersion()
    {
        try
        {
            var root = FindZapretRoot();
            var serviceBat = Path.Combine(root, "service.bat");
            if (File.Exists(serviceBat))
            {
                foreach (var line in File.ReadLines(serviceBat).Take(15))
                {
                    var m = Regex.Match(line, @"LOCAL_VERSION=([^\s""]+)", RegexOptions.IgnoreCase);
                    if (m.Success) return m.Groups[1].Value.Trim();
                }
            }
        }
        catch { }

        return "2.0.0";
    }

    public static List<string> GetPresets()
    {
        return PresetManager.GetAvailablePresets();
    }

    public static string ParseArgumentsFromBatch(string batchFilename, string? gameFilterMode = null, bool forService = false)
    {
        return PresetManager.BuildFinalWinwsArguments(batchFilename, gameFilterMode, forService);
    }

    public static void StartBypass(string batchFilename, string? gameFilterMode = null)
    {
        if (IsRunning) StopBypass();
        KillAllWinwsProcesses();
        System.Threading.Thread.Sleep(200);

        PresetManager.EnsureUserListsExist();
        ListFileHelper.RepairAllListsInDirectory(FindListsDirectory());
        EnableTcpTimestamps();

        _activePreset = batchFilename;
        _activeGameFilterMode = gameFilterMode;

        var root = FindZapretRoot();
        var winwsPath = GetWinwsExecutablePath(root);
        var args = ParseArgumentsFromBatch(batchFilename, gameFilterMode, forService: false);

        Log($"[SERVICE] Запуск {batchFilename} (winws2.exe, фоновый режим)...");
        Log($"[CMD] \"{winwsPath}\" {args}");

        var startInfo = new ProcessStartInfo
        {
            FileName = winwsPath,
            Arguments = args,
            WorkingDirectory = Path.Combine(root, "bin"),
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };

        try
        {
            _runningProcess = new Process { StartInfo = startInfo };
            _runningProcess.EnableRaisingEvents = true;
            _runningProcess.Exited += (s, e) =>
            {
                OnStatusChanged?.Invoke(false);
                Log("[SERVICE] Процесс winws2.exe завершён.");
            };

            _runningProcess.Start();
            OnStatusChanged?.Invoke(true);
            Log($"[SERVICE] winws2.exe успешно запущен в фоновом режиме (PID: {_runningProcess.Id}).");
        }
        catch (Exception ex)
        {
            Log($"[SERVICE ERROR] Не удалось запустить winws2.exe: {ex.Message}");
            _runningProcess = null;
            OnStatusChanged?.Invoke(false);
        }
    }

    public static void StopBypass()
    {
        if (_runningProcess != null)
        {
            try
            {
                if (!_runningProcess.HasExited)
                {
                    Log("[SERVICE] Завершение процесса winws2.exe...");
                    _runningProcess.Kill(entireProcessTree: true);
                }
            }
            catch (Exception ex)
            {
                Log($"[SERVICE ERROR] Ошибка при завершении процесса: {ex.Message}");
            }
            finally
            {
                _runningProcess.Dispose();
                _runningProcess = null;
                OnStatusChanged?.Invoke(false);
                Log("[SERVICE] Процесс winws2.exe завершен.");
            }
        }

        KillAllWinwsProcesses();
        _activePreset = "";
        _activeGameFilterMode = null;
    }

    public static void KillAllWinwsProcesses()
    {
        foreach (var procName in new[] { "winws2", "winws" })
        {
            try
            {
                foreach (var proc in Process.GetProcessesByName(procName))
                {
                    try
                    {
                        proc.Kill(true);
                        Log($"[SERVICE] Принудительно завершен процесс {procName}.exe (PID: {proc.Id})");
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                Log($"[SERVICE ERROR] Не удалось завершить процессы {procName}.exe: {ex.Message}");
            }
        }
    }

    public static string ExecuteCommand(string fileName, string arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using var process = Process.Start(startInfo);
            if (process == null) return RunElevated(fileName, arguments);
            var output = process.StandardOutput.ReadToEnd();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode == 5 || output.Contains("Access is denied", StringComparison.OrdinalIgnoreCase))
                return RunElevated(fileName, arguments);
            return string.IsNullOrWhiteSpace(error) ? output : $"{output}\nError: {error}";
        }
        catch (Exception ex)
        {
            return $"Исключение при вызове {fileName}: {ex.Message}";
        }
    }

    public static bool IsServiceInstalled() => Win32ServiceManager.IsServiceInstalled("zapret");
    public static string GetServiceStatus() => Win32ServiceManager.GetServiceStatusName("zapret");

    public static string FormatServiceStatusRu(string? rawStatus)
    {
        return (rawStatus ?? "").ToUpperInvariant() switch
        {
            "RUNNING" => LocalizationService.T("Работает", "Running"),
            "STOPPED" or "ОТКЛЮЧЕН" => LocalizationService.T("Остановлена", "Stopped"),
            "START_PENDING" => LocalizationService.T("Запускается", "Starting"),
            "STOP_PENDING" => LocalizationService.T("Останавливается", "Stopping"),
            "NOT_INSTALLED" or "НЕ УСТАНОВЛЕНА" => LocalizationService.T("Не установлена", "Not installed"),
            _ => string.IsNullOrWhiteSpace(rawStatus) ? LocalizationService.T("Неизвестно", "Unknown") : rawStatus
        };
    }

    public static string InstallService(string batchFilename, string? gameFilterMode = null)
    {
        Log("[SERVICE] Остановка и удаление предыдущей службы zapret...");
        RemoveService();

        EnableTcpTimestamps();
        PresetManager.EnsureUserListsExist();
        ListFileHelper.RepairAllListsInDirectory(FindListsDirectory());

        if (!ServiceStagingManager.PrepareAndVerifyServiceDirectory(out var serviceRoot, out var stageError))
        {
            Log($"[SERVICE ERROR] Не удалось подготовить защищённый каталог службы: {stageError}");
            return LocalizationService.T(
                $"Ошибка подготовки защищённого каталога службы: {stageError}",
                $"Failed to prepare hardened service directory: {stageError}");
        }

        var winwsPath = Path.Combine(serviceRoot, "bin", "winws2.exe");
        var args = ParseArgumentsFromBatch(batchFilename, gameFilterMode, forService: true);
        if (string.IsNullOrWhiteSpace(args))
        {
            ServiceStagingManager.CleanupServiceDirectory();
            return LocalizationService.T(
                "Ошибка разбора параметров выбранного пресета для службы.",
                "Failed to parse selected preset arguments for service.");
        }

        if (!ServiceStagingManager.VerifyServiceIntegrity(serviceRoot, out var preCreateErr))
        {
            ServiceStagingManager.CleanupServiceDirectory();
            Log($"[SERVICE ERROR] Нарушена целостность файлов перед созданием службы: {preCreateErr}");
            return LocalizationService.T(
                $"Ошибка целостности файлов службы: {preCreateErr}",
                $"Service file integrity check failed: {preCreateErr}");
        }

        var binaryPathWithArgs = $"\"{winwsPath}\" {args}";
        Log($"[SERVICE] Установка службы Windows zapret ({winwsPath}): {binaryPathWithArgs}");

        bool created = Win32ServiceManager.CreateWinwsService(
            "zapret",
            "zapret",
            binaryPathWithArgs,
            "Zapret DPI bypass software");

        if (!created)
        {
            var escaped = binaryPathWithArgs.Replace("\"", "\\\"");
            var createResult = ExecuteCommand("sc.exe", $"create zapret binPath= \"{escaped}\" DisplayName= \"zapret\" start= auto");
            created = createResult.Contains("SUCCESS", StringComparison.OrdinalIgnoreCase);
        }

        if (created)
        {
            if (!ServiceStagingManager.VerifyServiceIntegrity(serviceRoot, out var preStartErr))
            {
                RemoveService();
                Log($"[SERVICE ERROR] Повторная проверка целостности перед запуском не пройдена: {preStartErr}");
                return LocalizationService.T(
                    $"Ошибка целостности файлов службы перед запуском: {preStartErr}",
                    $"Pre-start service integrity check failed: {preStartErr}");
            }

            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services\zapret", true);
                if (key != null)
                {
                    var strategyName = Path.GetFileNameWithoutExtension(batchFilename);
                    key.SetValue("zapret-discord-youtube", strategyName);
                }
            }
            catch (Exception ex)
            {
                Log($"[SERVICE WARNING] Не удалось записать имя стратегии в реестр: {ex.Message}");
            }

            Log("[SERVICE] Запуск службы zapret...");
            bool started = Win32ServiceManager.StartWin32Service("zapret");
            if (!started)
            {
                ExecuteCommand("sc.exe", "start zapret");
            }
            return LocalizationService.T("Служба успешно установлена и запущена.", "Service installed and started.");
        }

        ServiceStagingManager.CleanupServiceDirectory();
        return LocalizationService.T("Ошибка при установке службы zapret.", "Failed to install zapret service.");
    }

    public static string RemoveService()
    {
        Log("[SERVICE] Остановка и удаление службы zapret...");
        Win32ServiceManager.RemoveWin32Service("zapret");
        Win32ServiceManager.RemoveWin32Service("WinDivert");
        Win32ServiceManager.RemoveWin32Service("WinDivert14");

        ExecuteCommand("sc.exe", "stop zapret");
        ExecuteCommand("sc.exe", "delete zapret");
        ExecuteCommand("sc.exe", "stop WinDivert");
        ExecuteCommand("sc.exe", "delete WinDivert");
        ExecuteCommand("sc.exe", "stop WinDivert14");
        ExecuteCommand("sc.exe", "delete WinDivert14");

        KillAllWinwsProcesses();
        ServiceStagingManager.CleanupServiceDirectory();
        return "Служба zapret удалена.";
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

    public static void EnableTcpTimestamps()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services\Tcpip\Parameters", true);
            if (key != null)
            {
                var val = key.GetValue("Tcp1323Opts");
                if (val == null || Convert.ToInt32(val) != 1)
                {
                    key.SetValue("Tcp1323Opts", 1, Microsoft.Win32.RegistryValueKind.DWord);
                    Log("[SERVICE] TCP Timestamps включены в реестре (Tcp1323Opts = 1).");
                }
            }
        }
        catch (Exception ex)
        {
            Log($"[SERVICE WARNING] Ошибка записи TCP Timestamps в реестр: {ex.Message}");
            RunElevated("netsh.exe", "interface tcp set global timestamps=enabled");
        }
    }

    private static HttpClient CreatePinnedHttpClient(TimeSpan timeout)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false
        };
        var client = new HttpClient(handler)
        {
            Timeout = timeout
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretMirrlyGUI/2.1.3");
        return client;
    }

    private static bool VerifySha256(byte[] data, string expectedHex)
    {
        byte[] actualHash = SHA256.HashData(data);
        byte[] expectedBytes = Convert.FromHexString(expectedHex);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedBytes);
    }

    private static bool ValidateIpsetContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return false;

        int entryCount = 0;
        foreach (var raw in content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;

            int slash = line.IndexOf('/');
            string ipPart = slash >= 0 ? line.Substring(0, slash) : line;
            if (!IPAddress.TryParse(ipPart, out var addr)) return false;

            if (slash >= 0)
            {
                if (!int.TryParse(line.Substring(slash + 1), out int prefix)) return false;
                int maxPrefix = addr.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? 128 : 32;
                if (prefix < 0 || prefix > maxPrefix) return false;
            }

            entryCount++;
        }

        return entryCount > 0;
    }

    private static bool ValidateHostsContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return false;

        int entryCount = 0;
        foreach (var raw in content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;

            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return false;
            if (!IPAddress.TryParse(parts[0], out _)) return false;

            for (int i = 1; i < parts.Length; i++)
            {
                var host = parts[i];
                if (!Regex.IsMatch(host, @"^[A-Za-z0-9]([A-Za-z0-9\-\.]{0,251}[A-Za-z0-9])?$"))
                    return false;
            }

            entryCount++;
        }

        return entryCount > 0;
    }

    public static async Task<bool> UpdateIpsetListAsync()
    {
        var ipsetFile = Path.Combine(FindListsDirectory(), "ipset-all.txt");
        var backupFile = ipsetFile + ".backup";
        string url = $"https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/{PinnedFlowsealCommit}/.service/ipset-service.txt";

        try
        {
            Log($"[SERVICE] Скачивание ipset-all.txt (commit {PinnedFlowsealCommit[..8]})...");
            using var client = CreatePinnedHttpClient(TimeSpan.FromSeconds(12));
            var response = await client.GetAsync(url);
            if (response.IsSuccessStatusCode)
            {
                var bytes = await response.Content.ReadAsByteArrayAsync();
                if (!VerifySha256(bytes, ExpectedIpsetSha256))
                {
                    Log("[SERVICE ERROR] Нарушена контрольная сумма SHA-256 файла ipset-service.txt. Запись отменена.");
                    return false;
                }

                var content = Encoding.UTF8.GetString(bytes);
                if (!ValidateIpsetContent(content))
                {
                    Log("[SERVICE ERROR] Формат загруженного ipset-service.txt не прошёл валидацию.");
                    return false;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(ipsetFile)!);
                ListFileHelper.WriteNormalizedText(ipsetFile, content);

                if (File.Exists(backupFile)) File.Delete(backupFile);
                File.Copy(ipsetFile, backupFile);
                var applyRes = ApplyListChangesToActiveBypass();
                if (!string.IsNullOrEmpty(applyRes.Error))
                {
                    Log($"[SERVICE WARNING] ipset-all.txt сохранён, но возникла ошибка применения: {applyRes.Error}");
                }

                Log("[SERVICE] Список ipset-all.txt успешно проверен (SHA-256) и обновлен.");
                return true;
            }
            else
            {
                Log($"[SERVICE ERROR] Ошибка скачивания ipset (HTTP {(int)response.StatusCode}). Пробуем резервную копию...");
                if (File.Exists(backupFile))
                {
                    File.Copy(backupFile, ipsetFile, overwrite: true);
                    ListFileHelper.RepairFileIfCorrupted(ipsetFile);
                    ApplyListChangesToActiveBypass();
                    return true;
                }
                return false;
            }
        }
        catch (Exception ex)
        {
            Log($"[SERVICE ERROR] Ошибка сети при обновлении ipset: {ex.Message}. Пробуем резервную копию...");
            if (File.Exists(backupFile))
            {
                File.Copy(backupFile, ipsetFile, overwrite: true);
                ListFileHelper.RepairFileIfCorrupted(ipsetFile);
                ApplyListChangesToActiveBypass();
                return true;
            }
            return false;
        }
    }

    public static ListApplyResult ApplyListChangesToActiveBypass()
    {
        bool localRunning = IsRunning;
        bool serviceInstalled = IsServiceInstalled();
        bool serviceRunning = serviceInstalled &&
                              string.Equals(GetServiceStatus(), "RUNNING", StringComparison.OrdinalIgnoreCase);

        bool serviceSynced = false;
        bool serviceRestarted = false;
        bool localRestarted = false;
        string? error = null;

        if (serviceInstalled)
        {
            serviceSynced = ServiceStagingManager.SyncListsIfServiceInstalled(out var syncErr);
            if (!serviceSynced)
            {
                error = syncErr ?? LocalizationService.T("Не удалось синхронизировать списки со службой.", "Failed to sync lists to service.");
                Log($"[SERVICE ERROR] {error}");
            }
            else if (serviceRunning)
            {
                bool stopped = Win32ServiceManager.StopWin32Service("zapret");
                if (!stopped)
                {
                    ExecuteCommand("sc.exe", "stop zapret");
                }

                for (int i = 0; i < 25; i++)
                {
                    var st = GetServiceStatus();
                    if (!string.Equals(st, "RUNNING", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(st, "STOP_PENDING", StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }
                    System.Threading.Thread.Sleep(200);
                }

                bool started = Win32ServiceManager.StartWin32Service("zapret");
                if (!started)
                {
                    var scRes = ExecuteCommand("sc.exe", "start zapret");
                    started = !scRes.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase) &&
                              !scRes.Contains("FAILED", StringComparison.OrdinalIgnoreCase);
                }

                if (started)
                {
                    serviceRestarted = true;
                    Log("[SERVICE] Списки синхронизированы, служба zapret перезапущена.");
                }
                else
                {
                    error = LocalizationService.T("Не удалось перезапустить службу zapret.", "Failed to restart zapret service.");
                    Log($"[SERVICE ERROR] {error}");
                }
            }
        }

        if (localRunning)
        {
            string presetToRestart = !string.IsNullOrWhiteSpace(_activePreset)
                ? _activePreset
                : (!string.IsNullOrWhiteSpace(SettingsManager.Instance.LastSelectedPreset)
                    ? SettingsManager.Instance.LastSelectedPreset
                    : "general.bat");
            string modeToRestart = !string.IsNullOrWhiteSpace(_activeGameFilterMode)
                ? _activeGameFilterMode
                : PresetManager.GetGameFilterConfig().Mode;

            StartBypass(presetToRestart, modeToRestart);
            localRestarted = IsRunning;
            if (localRestarted)
            {
                Log($"[SERVICE] Списки обновлены, процесс winws2.exe перезапущен ({presetToRestart}).");
            }
            else if (error == null)
            {
                error = LocalizationService.T("Не удалось перезапустить winws2.exe после сохранения списков.", "Failed to restart winws2.exe after saving lists.");
            }
        }

        return new ListApplyResult(localRestarted, serviceSynced, serviceRestarted, error);
    }

    public static async Task<(bool NeedsUpdate, string CurrentStatus, string? DownloadedContent)> CheckHostsStatusAsync()
    {
        var hostsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
        string url = $"https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/{PinnedFlowsealCommit}/.service/hosts";

        try
        {
            if (!File.Exists(hostsFile))
                return (true, LocalizationService.T("Файл hosts не найден", "hosts file not found"), null);

            string? remoteContent = null;
            bool hashMismatch = false;
            try
            {
                using var client = CreatePinnedHttpClient(TimeSpan.FromSeconds(10));
                var response = await client.GetAsync(url);
                if (response.IsSuccessStatusCode)
                {
                    var bytes = await response.Content.ReadAsByteArrayAsync();
                    if (VerifySha256(bytes, ExpectedHostsSha256))
                    {
                        var candidate = Encoding.UTF8.GetString(bytes);
                        if (ValidateHostsContent(candidate))
                            remoteContent = candidate;
                    }
                    else
                    {
                        hashMismatch = true;
                        Log("[SERVICE ERROR] Ошибка проверки SHA-256 эталонного файла hosts Flowseal.");
                    }
                }
            }
            catch { }

            if (hashMismatch)
                return (false, LocalizationService.T("Ошибка проверки SHA-256 эталонного hosts Flowseal", "Flowseal hosts SHA-256 verification failed"), null);

            var localContent = await File.ReadAllTextAsync(hostsFile, Encoding.UTF8);

            // Flowseal v2.0.0 checks for stale youtube.com / youtu.be entries in hosts
            if (localContent.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
                localContent.Contains("youtu.be", StringComparison.OrdinalIgnoreCase))
            {
                return (true, LocalizationService.T("В hosts обнаружены записи youtube.com/youtu.be, которые могут нарушать работу YouTube", "youtube.com/youtu.be entries found in hosts; may break YouTube"), remoteContent);
            }

            if (string.IsNullOrWhiteSpace(remoteContent))
            {
                return (false, LocalizationService.T("Не удалось загрузить эталонный hosts из Flowseal (проверка локально)", "Could not download Flowseal reference hosts (checked locally)"), null);
            }

            var remoteLines = remoteContent.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => !string.IsNullOrEmpty(l))
                .ToList();

            if (remoteLines.Count == 0)
                return (false, LocalizationService.T("Файл hosts актуален", "hosts file is up to date"), remoteContent);

            bool hasFirst = localContent.Contains(remoteLines.First(), StringComparison.OrdinalIgnoreCase);
            bool hasLast = localContent.Contains(remoteLines.Last(), StringComparison.OrdinalIgnoreCase);

            return (hasFirst && hasLast)
                ? (false, LocalizationService.T("Файл hosts в актуальном состоянии (Flowseal)", "hosts file is up to date (Flowseal)"), remoteContent)
                : (true, LocalizationService.T("Требуется обновление записей hosts из Flowseal", "Flowseal hosts entries update recommended"), remoteContent);
        }
        catch (Exception ex)
        {
            return (false, LocalizationService.T($"Ошибка проверки hosts: {ex.Message}", $"hosts check error: {ex.Message}"), null);
        }
    }

    public static async Task<(bool Success, int RemovedCount)> CleanHostsDiscordEntriesAsync()
    {
        var hostsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
        try
        {
            Log("[SERVICE] Очистка файла hosts от устаревших записей Discord/YouTube...");
            if (!File.Exists(hostsFile)) return (true, 0);

            var localContent = await File.ReadAllTextAsync(hostsFile, Encoding.UTF8);
            var lines = localContent.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

            var cleanLines = lines.Where(l =>
                !l.Contains("discord", StringComparison.OrdinalIgnoreCase) &&
                !l.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) &&
                !l.Contains("youtu.be", StringComparison.OrdinalIgnoreCase) &&
                !l.Contains("zapret-tracker", StringComparison.OrdinalIgnoreCase)
            ).ToList();

            int removed = lines.Length - cleanLines.Count;
            if (removed <= 0)
            {
                Log("[SERVICE] В файле hosts нет конфликтующих записей.");
                return (true, 0);
            }

            var tempFile = Path.GetTempFileName();
            await File.WriteAllLinesAsync(tempFile, cleanLines, Encoding.UTF8);

            var arguments = $"/c copy /y \"{tempFile}\" \"{hostsFile}\" & ipconfig /flushdns";
            var res = RunElevated("cmd.exe", arguments);

            try { File.Delete(tempFile); } catch { }
            Log($"[SERVICE] Удалено {removed} записей из hosts. Результат: {res}");
            return (true, removed);
        }
        catch (Exception ex)
        {
            Log($"[SERVICE ERROR] Ошибка при очистке hosts: {ex.Message}");
            return (false, 0);
        }
    }

    public static async Task<bool> ApplyHostsUpdateAsync(string? content)
    {
        var hostsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");

        try
        {
            Log("[SERVICE] Обновление файла hosts...");

            if (string.IsNullOrWhiteSpace(content))
            {
                Log("[SERVICE ERROR] Отклонена попытка записи пустого содержимого hosts.");
                return false;
            }

            var rawBytes = Encoding.UTF8.GetBytes(content);
            if (!VerifySha256(rawBytes, ExpectedHostsSha256) || !ValidateHostsContent(content))
            {
                Log("[SERVICE ERROR] Отклонена запись hosts: не пройдена проверка SHA-256 или формата.");
                return false;
            }

            var localContent = File.Exists(hostsFile) ? await File.ReadAllTextAsync(hostsFile, Encoding.UTF8) : "";

            var pattern = @"#\s*zapret-discord-youtube\s*start.*#\s*zapret-discord-youtube\s*end";
            var cleanContent = Regex.Replace(localContent, pattern, "", RegexOptions.Singleline | RegexOptions.IgnoreCase).Trim();

            var managedBlock = "# zapret-discord-youtube start\r\n" + content.Trim() + "\r\n# zapret-discord-youtube end";
            var newHostsContent = string.IsNullOrEmpty(cleanContent)
                ? managedBlock + "\r\n"
                : cleanContent + "\r\n\r\n" + managedBlock + "\r\n";

            try
            {
                await File.WriteAllTextAsync(hostsFile, newHostsContent, Encoding.UTF8);
                ExecuteCommand("ipconfig.exe", "/flushdns");
            }
            catch (UnauthorizedAccessException)
            {
                var tempFile = Path.GetTempFileName();
                await File.WriteAllTextAsync(tempFile, newHostsContent, Encoding.UTF8);
                var arguments = $"/c copy /y \"{tempFile}\" \"{hostsFile}\" & ipconfig /flushdns";
                RunElevated("cmd.exe", arguments);
                try { File.Delete(tempFile); } catch { }
            }

            Log("[SERVICE] Файл hosts обновлён после проверки SHA-256.");
            return true;
        }
        catch (Exception ex)
        {
            Log($"[SERVICE ERROR] Исключение при обновлении hosts: {ex.Message}");
            return false;
        }
    }

    public static async Task<(bool UpdateAvailable, string CurrentVersion, string LatestVersion, string DownloadUrl, string StatusText)> CheckForUpdatesAsync()
    {
        string currentVersion = GetLocalZapretVersion();
        const string fallbackUrl = "https://github.com/Flowseal/zapret-discord-youtube/releases/latest";
        const string latestReleaseApiUrl = "https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/latest";

        try
        {
            using var client = CreatePinnedHttpClient(TimeSpan.FromSeconds(8));
            var response = await client.GetAsync(latestReleaseApiUrl);

            if (!response.IsSuccessStatusCode)
            {
                return (false, currentVersion, currentVersion, fallbackUrl, LocalizationService.T($"Ошибка проверки версии ядра: HTTP {(int)response.StatusCode}", $"Core version check failed: HTTP {(int)response.StatusCode}"));
            }

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var latestVersion = root.TryGetProperty("tag_name", out var tagProp)
                ? (tagProp.GetString() ?? "").Trim()
                : "";
            var releaseUrl = root.TryGetProperty("html_url", out var urlProp)
                ? (urlProp.GetString() ?? "").Trim()
                : fallbackUrl;

            if (string.IsNullOrEmpty(latestVersion))
            {
                return (false, currentVersion, currentVersion, fallbackUrl, LocalizationService.T("Получен пустой ответ от GitHub Releases.", "Empty response from GitHub Releases."));
            }

            if (AppUpdateService.IsNewerVersion(currentVersion, latestVersion))
            {
                return (true, currentVersion, latestVersion, releaseUrl, LocalizationService.T($"Доступна новая версия Flowseal: {latestVersion}", $"New Flowseal version available: {latestVersion}"));
            }

            return (false, currentVersion, currentVersion, fallbackUrl, LocalizationService.T($"Установлена актуальная версия Flowseal ({currentVersion}).", $"Flowseal is up to date ({currentVersion})."));
        }
        catch (Exception ex)
        {
            return (false, currentVersion, currentVersion, fallbackUrl, LocalizationService.T($"Не удалось проверить обновления Flowseal: {ex.Message}", $"Failed to check Flowseal updates: {ex.Message}"));
        }
    }
}
