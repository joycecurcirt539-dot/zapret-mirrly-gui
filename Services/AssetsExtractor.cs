using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace ZapretMirrlyGUI.Services;

public static class AssetsExtractor
{
    public static string GetAppDataRoot()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapretMirrlyGUI");
    }

    public static string GetAssetsPath()
    {
        return Path.Combine(GetAppDataRoot(), "Assets");
    }

    public static string GetNativePath()
    {
        return Path.Combine(GetAppDataRoot(), "native");
    }

    public static string GetMirrlyEngineDllPath()
    {
        return Path.Combine(GetNativePath(), "mirrlyengine.dll");
    }

    public static string GetZapretPath()
    {
        return Path.Combine(GetAppDataRoot(), "zapret");
    }

    public static void ExtractEverythingIfNeeded(bool force = false)
    {
        var appDataRoot = GetAppDataRoot();
        if (!Directory.Exists(appDataRoot))
        {
            Directory.CreateDirectory(appDataRoot);
        }

        var versionFile = Path.Combine(appDataRoot, "gui_version.txt");
        var currentVersion = AppUpdateService.CurrentGuiVersion;
        bool versionChanged = true;

        if (File.Exists(versionFile))
        {
            try
            {
                var savedVersion = File.ReadAllText(versionFile).Trim();
                if (string.Equals(savedVersion, currentVersion, StringComparison.OrdinalIgnoreCase))
                {
                    versionChanged = false;
                }
            }
            catch { }
        }

        if (versionChanged || force)
        {
            CleanupLegacyZapretFiles(appDataRoot);
        }

        var assembly = Assembly.GetExecutingAssembly();

        // 1. Extract UI Assets
        var assetsDir = GetAssetsPath();
        Directory.CreateDirectory(assetsDir);

        string[] assets = { "AppIcon.ico", "AppIconMonoLight.ico", "AppIconMonoDark.ico", "SidebarLogoNav.png", "cloudtips-qr-code.png" };
        foreach (var asset in assets)
        {
            string destPath = Path.Combine(assetsDir, asset);
            if (!File.Exists(destPath) || versionChanged || force)
            {
                string resourceName = $"ZapretMirrlyGUI.Assets.{asset}";
                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream != null)
                {
                    using var fileStream = File.Create(destPath);
                    stream.CopyTo(fileStream);
                }
            }
        }

        // 2. Extract mirrlyengine.dll native binary
        ExtractMirrlyEngineDll(assembly, versionChanged || force);

        // 3. Extract Zapret v2.0.0 archive
        var zapretDir = GetZapretPath();
        var winws2Path = Path.Combine(zapretDir, "bin", "winws2.exe");
        var luaBlobsPath = Path.Combine(zapretDir, "lua", "blobs.lua");

        if (!Directory.Exists(zapretDir) || !File.Exists(winws2Path) || !File.Exists(luaBlobsPath) || versionChanged || force)
        {
            ExtractZapretArchive(assembly, zapretDir, versionChanged || force);
        }

        if (versionChanged || force)
        {
            try
            {
                File.WriteAllText(versionFile, currentVersion);
            }
            catch { }
        }
    }

    private static void ExtractMirrlyEngineDll(Assembly assembly, bool overwrite)
    {
        var nativeDir = GetNativePath();
        Directory.CreateDirectory(nativeDir);

        var destDll = GetMirrlyEngineDllPath();
        if (File.Exists(destDll) && !overwrite)
        {
            return;
        }

        const string resourceName = "ZapretMirrlyGUI.Assets.mirrlyengine.dll";
        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream == null) return;

        try
        {
            using var fileStream = File.Create(destDll);
            stream.CopyTo(fileStream);
        }
        catch
        {
            // DLL may already be loaded in-process during forced reset; keep existing loaded binary.
        }
    }

    private static void ExtractZapretArchive(Assembly assembly, string zapretDir, bool overwriteLists)
    {
        const string resourceName = "ZapretMirrlyGUI.Assets.zapret.zip";
        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream == null) return;

        using var archive = new ZipArchive(stream);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;

            var destPath = Path.GetFullPath(Path.Combine(zapretDir, entry.FullName));
            if (!destPath.StartsWith(zapretDir, StringComparison.OrdinalIgnoreCase)) continue;

            var fileName = Path.GetFileName(destPath);
            bool isUserList = fileName.EndsWith("-user.txt", StringComparison.OrdinalIgnoreCase);

            // Never clobber user-customized lists if they already exist
            if (isUserList && File.Exists(destPath))
            {
                continue;
            }

            if (entry.FullName.StartsWith("lists/", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(destPath) && !overwriteLists)
            {
                continue;
            }

            var parentDir = Path.GetDirectoryName(destPath);
            if (parentDir != null && !Directory.Exists(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            try
            {
                entry.ExtractToFile(destPath, true);
            }
            catch { }
        }
    }

    private static void CleanupLegacyZapretFiles(string appDataRoot)
    {
        try
        {
            var zapretDir = GetZapretPath();
            var legacyWinws = Path.Combine(zapretDir, "bin", "winws.exe");
            if (File.Exists(legacyWinws))
            {
                try { File.Delete(legacyWinws); } catch { }
            }

            // Remove stale v1 bat files in extracted zapret root before unpacking v2
            if (Directory.Exists(zapretDir))
            {
                foreach (var file in Directory.GetFiles(zapretDir, "*.bat"))
                {
                    try { File.Delete(file); } catch { }
                }
            }

            var legacyQr = Path.Combine(GetAssetsPath(), "dalink-qr-code.png");
            if (File.Exists(legacyQr))
            {
                try { File.Delete(legacyQr); } catch { }
            }

            // Clean up old incorrect extraction paths directly in appDataRoot
            var oldBin = Path.Combine(appDataRoot, "bin");
            if (Directory.Exists(oldBin)) Directory.Delete(oldBin, true);

            var oldLists = Path.Combine(appDataRoot, "lists");
            if (Directory.Exists(oldLists)) Directory.Delete(oldLists, true);

            var oldUtils = Path.Combine(appDataRoot, "utils");
            if (Directory.Exists(oldUtils)) Directory.Delete(oldUtils, true);

            var oldServiceBat = Path.Combine(appDataRoot, "service.bat");
            if (File.Exists(oldServiceBat)) File.Delete(oldServiceBat);

            foreach (var file in Directory.GetFiles(appDataRoot, "*.bat"))
            {
                try { File.Delete(file); } catch { }
            }
            foreach (var file in Directory.GetFiles(appDataRoot, "general*"))
            {
                try { File.Delete(file); } catch { }
            }
        }
        catch { }
    }

    public static void CleanAndReinstall()
    {
        // 1. Stop bypass and clean winws/winws2/WinDivert instances
        try
        {
            ZapretService.StopBypass();
        }
        catch { }

        System.Threading.Thread.Sleep(800);

        var zapretDir = GetZapretPath();

        // 2. Backup user domain lists & ipset backup
        var listsDir = Path.Combine(zapretDir, "lists");
        var backupListFiles = new Dictionary<string, string>();
        if (Directory.Exists(listsDir))
        {
            try
            {
                foreach (var file in Directory.GetFiles(listsDir, "*.txt"))
                {
                    var name = Path.GetFileName(file);
                    try
                    {
                        backupListFiles[name] = File.ReadAllText(file);
                    }
                    catch { }
                }
            }
            catch { }
        }

        // 3. Delete directory zapret
        try
        {
            if (Directory.Exists(zapretDir))
            {
                Directory.Delete(zapretDir, true);
            }
        }
        catch (Exception ex)
        {
            try
            {
                DeleteDirectoryContentsSafely(zapretDir);
            }
            catch
            {
                throw new Exception($"Не удалось полностью пересоздать папку zapret. Возможно, файлы заблокированы антивирусом. Детали: {ex.Message}", ex);
            }
        }

        // 4. Force extract everything
        ExtractEverythingIfNeeded(force: true);

        // 5. Restore user domain lists
        if (backupListFiles.Count > 0)
        {
            var newListsDir = Path.Combine(zapretDir, "lists");
            Directory.CreateDirectory(newListsDir);

            foreach (var kvp in backupListFiles)
            {
                try
                {
                    var targetFile = Path.Combine(newListsDir, kvp.Key);
                    File.WriteAllText(targetFile, kvp.Value, System.Text.Encoding.UTF8);
                }
                catch { }
            }
        }
    }

    private static void DeleteDirectoryContentsSafely(string path)
    {
        if (!Directory.Exists(path)) return;
        foreach (var file in Directory.GetFiles(path))
        {
            try { File.Delete(file); } catch { }
        }
        foreach (var dir in Directory.GetDirectories(path))
        {
            try
            {
                DeleteDirectoryContentsSafely(dir);
                Directory.Delete(dir, true);
            }
            catch { }
        }
    }
}
