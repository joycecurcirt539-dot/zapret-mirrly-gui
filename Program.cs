using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using ZapretMirrlyGUI.Services;

namespace ZapretMirrlyGUI;

public static class Program
{
    private const uint MB_OK = 0x00000000;
    private const uint MB_ICONERROR = 0x00000010;
    private static Mutex? _singleInstanceMutex;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    [STAThread]
    public static void Main(string[] args)
    {
        bool skipAdminCheck = args.Contains("--no-admin-check");
        if (!IsAdministrator() && !skipAdminCheck)
        {
            try
            {
                var processInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = Environment.ProcessPath,
                    UseShellExecute = true,
                    Verb = "runas",
                    Arguments = string.Join(" ", args)
                };
                System.Diagnostics.Process.Start(processInfo);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // User cancelled UAC prompt or failed to elevate
            }
            return;
        }

        bool skipSingleInstance = args.Contains("--qa-instance");
        if (!skipSingleInstance)
        {
            _singleInstanceMutex = new Mutex(initiallyOwned: true, @"Local\ZapretMirrlyGUI.SingleInstance", out var createdNew);
            if (!createdNew)
            {
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
                return;
            }
        }

        try
        {
            Environment.SetEnvironmentVariable("MICROSOFT_WINDOWSAPPRUNTIME_BASE_DIRECTORY", AppContext.BaseDirectory);
            WinRT.ComWrappersSupport.InitializeComWrappers();

            Application.Start(p =>
            {
                var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                _ = new App();
            });
        }
        catch (Exception ex)
        {
            string logPath = WriteStartupCrashLog(ex);
            string msg =
                $"Не удалось запустить Zapret Mirrly GUI.\n\n" +
                $"Причина: {ex.GetType().Name}: {ex.Message}\n\n" +
                $"Что проверить:\n" +
                $"1. Установите Visual C++ 2015-2022 Redistributable (x64) или запустите установщик ZapretMirrlyGUI-Setup.exe.\n" +
                $"2. Убедитесь, что используется Windows 10 версии 1809 (17763) или выше (64-bit).\n\n" +
                $"Лог ошибки: {logPath}";
            try
            {
                MessageBoxW(IntPtr.Zero, msg, "Zapret Mirrly GUI — Ошибка запуска", MB_OK | MB_ICONERROR);
            }
            catch { }
        }
    }

    private static string WriteStartupCrashLog(Exception ex)
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ZapretMirrlyGUI",
                "crash_reports");
            Directory.CreateDirectory(dir);
            string logPath = Path.Combine(dir, "startup_crash.log");
            string entry =
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] STARTUP CRASH\n" +
                $"OS: {Environment.OSVersion}\n" +
                $"64BitOS: {Environment.Is64BitOperatingSystem} | 64BitProc: {Environment.Is64BitProcess}\n" +
                $"BaseDir: {AppContext.BaseDirectory}\n" +
                $"Exception: {ex}\n" +
                $"----------------------------------------\n";
            File.AppendAllText(logPath, entry);
            return logPath;
        }
        catch
        {
            return "(не удалось записать лог)";
        }
    }

    private static bool IsAdministrator()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var principal = new System.Security.Principal.WindowsPrincipal(identity);
        return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }
}
