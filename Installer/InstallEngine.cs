using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace ZapretMirrlyGUI.Setup;

internal static class InstallEngine
{
    public const string AppDisplayName = "Zapret Mirrly GUI";
    public const string AppPublisher = "MirrlyDev";
    public const string AppVersion = "2.1.3";
    public const string AppExeName = "ZapretMirrlyGUI.exe";
    public const string UninstallExeName = "Uninstall.exe";
    public const string InstallManifestFileName = ".zapret-mirrly-install-manifest.txt";
    public const string UninstallRegSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\ZapretMirrlyGUI";
    private const string StartupRegSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "ZapretMirrlyGUI";
    private const string PayloadResourceName = "ZapretMirrlyGUI.Setup.payload.zip";

    public static string GetDefaultInstallDirectory()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Zapret Mirrly GUI");
    }

    public static string? TryGetExistingInstallDirectory()
    {
        try
        {
            using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                .OpenSubKey(UninstallRegSubKey);
            if (key?.GetValue("InstallLocation") is string loc && !string.IsNullOrWhiteSpace(loc))
            {
                string trimmed = loc.TrimEnd('\\', '/');
                if (Directory.Exists(trimmed) && SystemChecks.ValidateInstallPath(trimmed, ru: false).IsValid)
                    return trimmed;
            }
        }
        catch { }

        string exeDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        if (SystemChecks.ValidateInstallPath(exeDir, ru: false).IsValid &&
            File.Exists(Path.Combine(exeDir, AppExeName)) &&
            (File.Exists(Path.Combine(exeDir, InstallManifestFileName)) ||
             File.Exists(Path.Combine(exeDir, UninstallExeName))))
        {
            return exeDir;
        }

        string defDir = GetDefaultInstallDirectory();
        if (File.Exists(Path.Combine(defDir, AppExeName)))
            return defDir;

        return null;
    }

    public static bool HasEmbeddedPayload()
    {
        return Assembly.GetExecutingAssembly().GetManifestResourceInfo(PayloadResourceName) != null;
    }

    public static async Task<(bool Ok, string Message)> InstallAsync(
        string installDir,
        bool installVcRedistIfMissing,
        bool createDesktopShortcut,
        bool createStartMenuShortcut,
        bool runAtStartup,
        bool ru,
        IProgress<(string Status, double Progress)> progress,
        CancellationToken ct)
    {
        var pathCheck = SystemChecks.ValidateInstallPath(installDir, ru);
        if (!pathCheck.IsValid)
        {
            return (false, pathCheck.ErrorMessage ?? (ru ? "Недопустимый путь установки." : "Invalid installation path."));
        }

        string targetDir = SystemChecks.NormalizeDirectoryPath(installDir);

        try
        {
            if (installVcRedistIfMissing && !SystemChecks.IsVcRedistX64Installed())
            {
                var (vcOk, vcMsg) = await SystemChecks.DownloadAndInstallVcRedistAsync(ru, progress, ct);
                if (!vcOk)
                {
                    return (false, vcMsg);
                }
            }

            progress.Report((ru ? "Остановка запущенных процессов и службы zapret..." : "Stopping running processes and zapret service...", 36));
            await Task.Run(() => StopRunningProcessesAndService(), ct);

            progress.Report((ru ? "Подготовка каталога установки..." : "Preparing installation folder...", 42));
            Directory.CreateDirectory(targetDir);

            progress.Report((ru ? "Распаковка файлов приложения..." : "Extracting application files...", 48));
            var installedFiles = await Task.Run(() => ExtractPayload(targetDir, ru, progress, ct), ct);

            progress.Report((ru ? "Установка деинсталлятора..." : "Copying uninstaller...", 86));
            string currentSetupExe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            string uninstallExe = Path.Combine(targetDir, UninstallExeName);
            if (!string.IsNullOrEmpty(currentSetupExe) && File.Exists(currentSetupExe) &&
                !string.Equals(currentSetupExe, uninstallExe, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(currentSetupExe, uninstallExe, overwrite: true);
            }
            installedFiles.Add(UninstallExeName);
            installedFiles.Add(InstallManifestFileName);
            WriteInstallManifest(targetDir, installedFiles);

            string mainExe = Path.Combine(targetDir, AppExeName);
            if (!File.Exists(mainExe))
            {
                return (false, ru
                    ? $"Ошибка: после распаковки не найден {AppExeName}."
                    : $"Error: {AppExeName} missing after extraction.");
            }

            progress.Report((ru ? "Создание ярлыков и регистрация в Windows..." : "Creating shortcuts and registering app...", 92));
            CreateShortcuts(targetDir, mainExe, uninstallExe, createDesktopShortcut, createStartMenuShortcut);
            RegisterUninstallEntry(targetDir, mainExe, uninstallExe);
            SetStartupEntry(mainExe, runAtStartup);

            progress.Report((ru ? "Настройка доступа Unigram UWP к локальному прокси..." : "Configuring Unigram UWP localhost loopback...", 96));
            SystemChecks.EnsureUnigramLoopbackExempt(ru);

            progress.Report((ru ? "Установка завершена." : "Installation completed.", 100));
            return (true, ru ? "Zapret Mirrly GUI успешно установлен." : "Zapret Mirrly GUI installed successfully.");
        }
        catch (OperationCanceledException)
        {
            return (false, ru ? "Установка отменена." : "Installation cancelled.");
        }
        catch (Exception ex)
        {
            return (false, ru ? $"Ошибка установки: {ex.Message}" : $"Installation failed: {ex.Message}");
        }
    }

    public static async Task<(bool Ok, string Message)> UninstallAsync(
        string installDir,
        bool removeUserData,
        bool ru,
        IProgress<(string Status, double Progress)> progress)
    {
        try
        {
            var pathCheck = SystemChecks.ValidateInstallPath(installDir, ru);
            if (!pathCheck.IsValid)
            {
                return (false, pathCheck.ErrorMessage ?? (ru
                    ? "Отказ от удаления: выбран защищённый или некорректный каталог."
                    : "Uninstall refused: target directory is protected or invalid."));
            }

            string targetDir = SystemChecks.NormalizeDirectoryPath(installDir);
            if (!HasAppInstallMarker(targetDir))
            {
                return (false, ru
                    ? $"В каталоге '{targetDir}' не найдены файлы Zapret Mirrly GUI."
                    : $"No Zapret Mirrly GUI installation markers found in '{targetDir}'.");
            }

            progress.Report((ru ? "Остановка приложения и служб..." : "Stopping application and services...", 20));
            await Task.Run(() =>
            {
                StopRunningProcessesAndService();
                DeleteWin32Service("zapret");
                DeleteWin32Service("WinDivert");
                DeleteWin32Service("WinDivert14");
            });

            progress.Report((ru ? "Удаление системных файлов службы..." : "Cleaning system service staging folder...", 45));
            string programDataService = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "ZapretMirrlyGUI");
            TryDeleteDirectory(programDataService);

            progress.Report((ru ? "Удаление ярлыков и записей реестра..." : "Removing shortcuts and registry keys...", 65));
            RemoveShortcutsAndRegistry();

            if (removeUserData)
            {
                progress.Report((ru ? "Удаление пользовательских настроек и списков..." : "Removing user settings and lists...", 78));
                string localData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ZapretMirrlyGUI");
                TryDeleteDirectory(localData);
            }

            progress.Report((ru ? "Удаление файлов программы..." : "Removing application files...", 90));
            RemoveInstallDirectoryFiles(targetDir);

            progress.Report((ru ? "Удаление завершено." : "Uninstallation completed.", 100));
            return (true, ru ? "Zapret Mirrly GUI удалён с компьютера." : "Zapret Mirrly GUI has been uninstalled.");
        }
        catch (Exception ex)
        {
            return (false, ru ? $"Ошибка удаления: {ex.Message}" : $"Uninstallation failed: {ex.Message}");
        }
    }

    private static List<string> ExtractPayload(
        string targetDir,
        bool ru,
        IProgress<(string Status, double Progress)> progress,
        CancellationToken ct)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(PayloadResourceName);
        if (stream == null)
        {
            throw new InvalidOperationException(ru
                ? "Внутренний архив payload.zip не найден в установщике."
                : "Embedded payload.zip archive was not found.");
        }

        string normalizedRoot = targetDir.EndsWith("\\", StringComparison.Ordinal) ? targetDir : targetDir + "\\";
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        int total = Math.Max(1, archive.Entries.Count);
        int done = 0;
        var extractedRelativePaths = new List<string>(archive.Entries.Count);

        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            done++;
            if (string.IsNullOrEmpty(entry.Name))
                continue;

            string destPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
            if (!destPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Unsafe zip entry path: {entry.FullName}");

            string? parent = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            entry.ExtractToFile(destPath, overwrite: true);
            extractedRelativePaths.Add(destPath.Substring(normalizedRoot.Length));

            if (done % 12 == 0 || done == total)
            {
                double pct = 48.0 + (36.0 * done / total);
                progress.Report((ru ? $"Распаковка ({done}/{total})..." : $"Extracting ({done}/{total})...", pct));
            }
        }

        return extractedRelativePaths;
    }

    private static void StopRunningProcessesAndService()
    {
        RunSc("stop zapret");
        foreach (string name in new[] { "ZapretMirrlyGUI", "winws2", "winws" })
        {
            try
            {
                foreach (var proc in Process.GetProcessesByName(name))
                {
                    try
                    {
                        if (proc.Id != Process.GetCurrentProcess().Id)
                        {
                            proc.Kill();
                            proc.WaitForExit(3000);
                        }
                    }
                    catch { }
                    finally { proc.Dispose(); }
                }
            }
            catch { }
        }
    }

    private static void DeleteWin32Service(string serviceName)
    {
        RunSc($"stop {serviceName}");
        RunSc($"delete {serviceName}");
    }

    private static void RunSc(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sc.exe"),
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            p?.WaitForExit(4000);
        }
        catch { }
    }

    private static void CreateShortcuts(string installDir, string mainExe, string uninstallExe, bool desktop, bool startMenu)
    {
        if (desktop)
        {
            string link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), $"{AppDisplayName}.lnk");
            CreateShortcutFile(link, mainExe, installDir, "Zapret Mirrly GUI");
        }

        if (startMenu)
        {
            string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppDisplayName);
            Directory.CreateDirectory(smDir);
            CreateShortcutFile(Path.Combine(smDir, $"{AppDisplayName}.lnk"), mainExe, installDir, "Zapret Mirrly GUI");
            if (File.Exists(uninstallExe))
            {
                CreateShortcutFile(Path.Combine(smDir, $"Uninstall {AppDisplayName}.lnk"), uninstallExe, installDir, "--uninstall");
            }
        }
    }

    private static void CreateShortcutFile(string lnkPath, string targetExe, string workingDir, string arguments)
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            object shell = Activator.CreateInstance(t)!;
            try
            {
                object shortcut = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath })!;
                try
                {
                    var st = shortcut.GetType();
                    st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe });
                    st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
                    if (arguments.StartsWith("--", StringComparison.Ordinal))
                        st.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
                    st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { $"{targetExe},0" });
                    st.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                }
                finally
                {
                    Marshal.FinalReleaseComObject(shortcut);
                }
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }
        catch { }
    }

    private static void RegisterUninstallEntry(string installDir, string mainExe, string uninstallExe)
    {
        try
        {
            long bytes = 0;
            foreach (var fi in new DirectoryInfo(installDir).GetFiles("*", SearchOption.AllDirectories))
                bytes += fi.Length;

            using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                .CreateSubKey(UninstallRegSubKey, writable: true);
            if (key == null) return;

            key.SetValue("DisplayName", AppDisplayName, RegistryValueKind.String);
            key.SetValue("DisplayVersion", AppVersion, RegistryValueKind.String);
            key.SetValue("Publisher", AppPublisher, RegistryValueKind.String);
            key.SetValue("DisplayIcon", mainExe, RegistryValueKind.String);
            key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
            key.SetValue("UninstallString", $"\"{uninstallExe}\" --uninstall", RegistryValueKind.String);
            key.SetValue("QuietUninstallString", $"\"{uninstallExe}\" --uninstall --silent", RegistryValueKind.String);
            key.SetValue("EstimatedSize", (int)Math.Max(1, bytes / 1024), RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("URLInfoAbout", "https://github.com/joycecurcirt539-dot/zapret-mirrly-gui", RegistryValueKind.String);
        }
        catch { }
    }

    private static void SetStartupEntry(string mainExe, bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegSubKey, writable: true);
            if (key == null) return;
            if (enabled)
                key.SetValue(StartupValueName, $"\"{mainExe}\"");
            else
                key.DeleteValue(StartupValueName, throwOnMissingValue: false);
        }
        catch { }
    }

    private static void RemoveShortcutsAndRegistry()
    {
        try
        {
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), $"{AppDisplayName}.lnk");
            if (File.Exists(desktopLnk)) File.Delete(desktopLnk);

            string userDesktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppDisplayName}.lnk");
            if (File.Exists(userDesktopLnk)) File.Delete(userDesktopLnk);

            string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppDisplayName);
            TryDeleteDirectory(smDir);

            using var runKey = Registry.CurrentUser.OpenSubKey(StartupRegSubKey, writable: true);
            runKey?.DeleteValue(StartupValueName, throwOnMissingValue: false);

            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            hklm.DeleteSubKeyTree(UninstallRegSubKey, throwOnMissingSubKey: false);
        }
        catch { }
    }

    private static bool HasAppInstallMarker(string installDir)
    {
        if (!Directory.Exists(installDir))
            return false;

        return File.Exists(Path.Combine(installDir, AppExeName)) ||
               File.Exists(Path.Combine(installDir, InstallManifestFileName)) ||
               File.Exists(Path.Combine(installDir, UninstallExeName));
    }

    private static void WriteInstallManifest(string targetDir, IEnumerable<string> relativePaths)
    {
        var normalized = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in relativePaths)
        {
            if (TryNormalizeRelativeManifestEntry(raw, out string clean))
                normalized.Add(clean);
        }

        string manifestPath = Path.Combine(targetDir, InstallManifestFileName);
        File.WriteAllLines(manifestPath, normalized, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static bool TryNormalizeRelativeManifestEntry(string? raw, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string candidate = raw!.Trim().Replace('/', '\\');
        if (string.IsNullOrEmpty(candidate) || Path.IsPathRooted(candidate))
            return false;

        var parts = candidate.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(p => p == "." || p == ".."))
            return false;

        normalized = string.Join("\\", parts);
        return true;
    }

    private static HashSet<string> CollectAppOwnedRelativeFiles(string installDir)
    {
        var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            AppExeName,
            UninstallExeName,
            InstallManifestFileName
        };

        string manifestPath = Path.Combine(installDir, InstallManifestFileName);
        if (File.Exists(manifestPath) && !SystemChecks.IsReparsePoint(manifestPath))
        {
            try
            {
                foreach (string line in File.ReadAllLines(manifestPath, Encoding.UTF8))
                {
                    if (TryNormalizeRelativeManifestEntry(line, out string clean))
                        owned.Add(clean);
                }
            }
            catch { }
        }

        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream(PayloadResourceName);
            if (stream != null)
            {
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name))
                        continue;
                    if (TryNormalizeRelativeManifestEntry(entry.FullName, out string clean))
                        owned.Add(clean);
                }
            }
        }
        catch { }

        return owned;
    }

    private static void RemoveInstallDirectoryFiles(string installDir)
    {
        var check = SystemChecks.ValidateInstallPath(installDir, ru: false);
        if (!check.IsValid || !Directory.Exists(installDir) || SystemChecks.IsReparsePoint(installDir))
            return;

        string normalizedRoot = installDir.EndsWith("\\", StringComparison.Ordinal) ? installDir : installDir + "\\";
        string currentExe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
        bool runningFromTarget = !string.IsNullOrEmpty(currentExe) &&
                                 currentExe.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);

        var ownedRelativeFiles = CollectAppOwnedRelativeFiles(installDir);
        var candidateSubDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string rel in ownedRelativeFiles)
        {
            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(Path.Combine(installDir, rel));
            }
            catch
            {
                continue;
            }

            if (!fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                continue;

            string? parent = Path.GetDirectoryName(fullPath);
            while (!string.IsNullOrEmpty(parent) &&
                   parent!.Length > installDir.Length &&
                   parent.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                candidateSubDirs.Add(parent);
                parent = Path.GetDirectoryName(parent);
            }

            if (string.Equals(fullPath, currentExe, StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                if (File.Exists(fullPath) && !SystemChecks.IsReparsePoint(fullPath))
                    File.Delete(fullPath);
            }
            catch { }
        }

        // Prune only subdirectories that were created for app files and are now completely empty.
        foreach (string subDir in candidateSubDirs.OrderByDescending(d => d.Length))
        {
            try
            {
                if (Directory.Exists(subDir) && !SystemChecks.IsReparsePoint(subDir))
                    Directory.Delete(subDir, recursive: false);
            }
            catch { }
        }

        if (runningFromTarget)
        {
            // Delete only Uninstall.exe and remove installDir ONLY if completely empty (never rmdir /s /q).
            try
            {
                string cmdExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
                Process.Start(new ProcessStartInfo
                {
                    FileName = cmdExe,
                    Arguments = $"/C ping -n 2 127.0.0.1 > nul & del /f /q \"{currentExe}\" & rmdir \"{installDir}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch { }
        }
        else
        {
            try
            {
                if (Directory.Exists(installDir))
                    Directory.Delete(installDir, recursive: false);
            }
            catch { }
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch { }
    }
}
