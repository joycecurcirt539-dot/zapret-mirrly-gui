using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace ZapretMirrlyGUI.Setup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string exeName = Path.GetFileName(Environment.GetCommandLineArgs().FirstOrDefault() ?? "");
        bool isUninstall = e.Args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)) ||
                           exeName.Equals(InstallEngine.UninstallExeName, StringComparison.OrdinalIgnoreCase);
        bool isSilent = e.Args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase));
        string? previewArg = e.Args.FirstOrDefault(a => a.StartsWith("--preview-view=", StringComparison.OrdinalIgnoreCase));
        string? previewView = previewArg != null ? previewArg.Substring("--preview-view=".Length).Trim() : null;

        if (isSilent)
        {
            RunSilentAsync(isUninstall).GetAwaiter().GetResult();
            Shutdown(0);
            return;
        }

        var win = new MainWindow(isUninstall, previewView);
        MainWindow = win;
        win.Show();
    }

    private static async Task RunSilentAsync(bool isUninstall)
    {
        var progress = new Progress<(string Status, double Progress)>(_ => { });
        if (isUninstall)
        {
            string? dir = InstallEngine.TryGetExistingInstallDirectory();
            if (!string.IsNullOrWhiteSpace(dir))
            {
                await InstallEngine.UninstallAsync(dir!, removeUserData: false, ru: true, progress);
            }
        }
        else
        {
            var report = SystemChecks.InspectSystem();
            if (!report.IsOsSupported)
                return;

            string dir = InstallEngine.GetDefaultInstallDirectory();
            await InstallEngine.InstallAsync(
                dir,
                installVcRedistIfMissing: !report.HasVcRedistX64,
                createDesktopShortcut: true,
                createStartMenuShortcut: true,
                runAtStartup: false,
                ru: true,
                progress,
                System.Threading.CancellationToken.None);
        }
    }
}
