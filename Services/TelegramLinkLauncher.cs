using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ZapretMirrlyGUI.Services;

/// <summary>
/// Resolves and launches desktop Telegram / fork clients or browser fallback
/// reliably even when running elevated or with broken tg:// registry associations.
/// </summary>
public static class TelegramLinkLauncher
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private static readonly string[] KnownProcessNames =
    [
        "Telegram",
        "AyuGram",
        "Velogram",
        "Kotatogram",
        "64Gram",
        "MaterialGram",
        "exteraGram",
        "Unigram"
    ];

    private static readonly string[] KnownProgIdPrefixes =
    [
        "tdesktop.tg",
        "ayugram.tg",
        "velogram.tg",
        "kotatogram.tg",
        "64gram.tg",
        "materialgram.tg",
        "exteragram.tg"
    ];

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public static bool TryOpenProxyLink(string tgUrl, out string statusMessage)
    {
        if (string.IsNullOrWhiteSpace(tgUrl))
        {
            statusMessage = LocalizationService.T("Пустая ссылка подключения Telegram.", "Empty Telegram connection link.");
            return false;
        }

        // Stage 1: Prefer an already running desktop client (bypasses stale tg:// UserChoice entries).
        foreach (string exePath in EnumerateRunningClientExecutables())
        {
            if (TryLaunchClientExecutable(exePath, tgUrl))
            {
                statusMessage = LocalizationService.T(
                    $"Ссылка передана в запущенный клиент ({Path.GetFileName(exePath)}).",
                    $"Link sent to running client ({Path.GetFileName(exePath)}).");
                return true;
            }
        }

        // Stage 2: Standard OS protocol handler (handles UWP Unigram and valid system associations).
        try
        {
            var psi = new ProcessStartInfo(tgUrl) { UseShellExecute = true };
            if (Process.Start(psi) != null)
            {
                statusMessage = LocalizationService.T("Ссылка открыта через обработчик tg://.", "Link opened via tg:// protocol handler.");
                return true;
            }
        }
        catch
        {
            // Fall through to verified registry & install-path candidates.
        }

        // Stage 3: Scan Windows registry tg:// and *.tg shell commands for existing executables.
        foreach (string exePath in EnumerateRegistryClientExecutables())
        {
            if (TryLaunchClientExecutable(exePath, tgUrl))
            {
                statusMessage = LocalizationService.T(
                    $"Ссылка открыта через найденный клиент ({Path.GetFileName(exePath)}).",
                    $"Link opened via registered client ({Path.GetFileName(exePath)}).");
                return true;
            }
        }

        // Stage 4: Scan standard desktop install directories.
        foreach (string exePath in EnumerateStandardInstallExecutables())
        {
            if (TryLaunchClientExecutable(exePath, tgUrl))
            {
                statusMessage = LocalizationService.T(
                    $"Клиент запущен по стандартному пути ({Path.GetFileName(exePath)}).",
                    $"Client launched from standard path ({Path.GetFileName(exePath)}).");
                return true;
            }
        }

        // Stage 5: Convert tg:// to https://t.me/ fallback in default browser.
        string? webUrl = ConvertToWebFallbackUrl(tgUrl);
        if (!string.IsNullOrEmpty(webUrl))
        {
            try
            {
                Process.Start(new ProcessStartInfo(webUrl) { UseShellExecute = true });
                statusMessage = LocalizationService.T(
                    "Клиент Telegram не найден локально — открыта веб-ссылка https://t.me.",
                    "Local Telegram client not found — opened https://t.me fallback link.");
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = LocalizationService.T(
                    $"Не удалось открыть Telegram и веб-ссылку: {ex.Message}",
                    $"Failed to open Telegram or web fallback link: {ex.Message}");
                return false;
            }
        }

        statusMessage = LocalizationService.T(
            "Клиент Telegram на ПК не найден и системная ассоциация tg:// недоступна.",
            "Telegram desktop client not found and tg:// protocol association is unavailable.");
        return false;
    }

    internal static IReadOnlyList<string> EnumerateRunningClientExecutables()
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string procName in KnownProcessNames)
        {
            Process[] procs;
            try
            {
                procs = Process.GetProcessesByName(procName);
            }
            catch
            {
                continue;
            }

            foreach (var proc in procs)
            {
                try
                {
                    // Skip UWP ApplicationFrameHost / containerizedStore paths that cannot accept desktop -- tg:// args directly.
                    string? path = TryGetProcessExecutablePath(proc);
                    if (!string.IsNullOrWhiteSpace(path) &&
                        File.Exists(path) &&
                        !path.Contains("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) &&
                        seen.Add(path))
                    {
                        results.Add(path);
                    }
                }
                catch
                {
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }

        return results;
    }

    internal static IReadOnlyList<string> EnumerateRegistryClientExecutables()
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAddFromKey(RegistryKey root, string subKeyPath)
        {
            try
            {
                using var key = root.OpenSubKey(subKeyPath);
                if (key?.GetValue(null) is not string cmd) return;
                string? exe = ExtractExecutablePathFromCommand(cmd);
                if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe) && seen.Add(exe))
                    results.Add(exe);
            }
            catch
            {
            }
        }

        TryAddFromKey(Registry.CurrentUser, @"Software\Classes\tg\shell\open\command");
        TryAddFromKey(Registry.LocalMachine, @"Software\Classes\tg\shell\open\command");

        foreach (string progId in KnownProgIdPrefixes)
        {
            TryAddFromKey(Registry.CurrentUser, $@"Software\Classes\{progId}\shell\open\command");
            TryAddFromKey(Registry.LocalMachine, $@"Software\Classes\{progId}\shell\open\command");
        }

        return results;
    }

    internal static IReadOnlyList<string> EnumerateStandardInstallExecutables()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        string[] candidates =
        [
            Path.Combine(appData, "Telegram Desktop", "Telegram.exe"),
            Path.Combine(localAppData, "Telegram Desktop", "Telegram.exe"),
            Path.Combine(programFiles, "Telegram Desktop", "Telegram.exe"),
            Path.Combine(programFilesX86, "Telegram Desktop", "Telegram.exe"),
            Path.Combine(appData, "AyuGram Desktop", "AyuGram.exe"),
            Path.Combine(localAppData, "AyuGram Desktop", "AyuGram.exe"),
            Path.Combine(appData, "Velogram Desktop", "Velogram.exe"),
            Path.Combine(localAppData, "Velogram Desktop", "Velogram.exe"),
            Path.Combine(appData, "Kotatogram Desktop", "Kotatogram.exe"),
            Path.Combine(localAppData, "Kotatogram Desktop", "Kotatogram.exe"),
            Path.Combine(appData, "64Gram Desktop", "Telegram.exe"),
            Path.Combine(localAppData, "64Gram Desktop", "Telegram.exe")
        ];

        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate) && seen.Add(candidate))
                results.Add(candidate);
        }
        return results;
    }

    internal static string? ConvertToWebFallbackUrl(string tgUrl)
    {
        if (tgUrl.StartsWith("tg://proxy?", StringComparison.OrdinalIgnoreCase))
            return "https://t.me/proxy?" + tgUrl["tg://proxy?".Length..];
        if (tgUrl.StartsWith("tg://socks?", StringComparison.OrdinalIgnoreCase))
            return "https://t.me/socks?" + tgUrl["tg://socks?".Length..];
        return null;
    }

    internal static string? ExtractExecutablePathFromCommand(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return null;
        string trimmed = Environment.ExpandEnvironmentVariables(commandLine.Trim());

        if (trimmed.StartsWith('"'))
        {
            int endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1)
                return trimmed[1..endQuote];
        }

        int exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx >= 0)
            return trimmed[..(exeIdx + 4)].Trim();

        int firstSpace = trimmed.IndexOf(' ');
        return firstSpace > 0 ? trimmed[..firstSpace] : trimmed;
    }

    private static string? TryGetProcessExecutablePath(Process proc)
    {
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, proc.Id);
        if (handle != IntPtr.Zero)
        {
            try
            {
                uint capacity = 1024;
                var sb = new StringBuilder((int)capacity);
                if (QueryFullProcessImageName(handle, 0, sb, ref capacity) && capacity > 0)
                    return sb.ToString();
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        try
        {
            return proc.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryLaunchClientExecutable(string exePath, string tgUrl)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty,
                UseShellExecute = false
            };
            psi.ArgumentList.Add("--");
            psi.ArgumentList.Add(tgUrl);
            return Process.Start(psi) != null;
        }
        catch
        {
            return false;
        }
    }
}
