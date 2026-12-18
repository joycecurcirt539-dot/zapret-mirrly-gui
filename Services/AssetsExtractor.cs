using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;

namespace ZapretMirrlyGUI.Services;

public enum ListsMigrationAction
{
    KeepAllExisting,
    UpdateSystemKeepUser,
    ReplaceAllWithNew
}

public sealed record PendingListsMigrationInfo(
    string PreviousVersion,
    string CurrentVersion,
    string TargetListsDirectory,
    List<string> DifferingSystemLists,
    List<string> ExistingUserLists,
    List<string> DifferingUserLists);

public static class AssetsExtractor
{
    private const string EmbeddedZapretResource = "ZapretMirrlyGUI.Assets.zapret.zip";

    public static event Action? ListsUpdatedExternally;

    public static void NotifyListsUpdatedExternally()
    {
        ListsUpdatedExternally?.Invoke();
    }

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

    private static bool DirectoryHasAnyTxtLists(string? listsDir)
    {
        if (string.IsNullOrWhiteSpace(listsDir) || !Directory.Exists(listsDir))
            return false;

        try
        {
            return Directory.EnumerateFiles(listsDir, "*.txt").Any();
        }
        catch
        {
            return false;
        }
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
        string savedVersion = "";
        bool versionFileExists = File.Exists(versionFile);
        bool versionChanged = true;

        if (versionFileExists)
        {
            try
            {
                savedVersion = File.ReadAllText(versionFile).Trim();
                if (string.Equals(savedVersion, currentVersion, StringComparison.OrdinalIgnoreCase))
                {
                    versionChanged = false;
                }
            }
            catch { }
        }

        var activeListsDir = ZapretService.FindListsDirectory();
        var zapretDir = GetZapretPath();
        var zapretListsDir = Path.Combine(zapretDir, "lists");
        bool hadExistingLists = DirectoryHasAnyTxtLists(activeListsDir) || DirectoryHasAnyTxtLists(zapretListsDir);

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

        // 3. Extract Zapret archive without overwriting any existing lists before user choice
        var winws2Path = Path.Combine(zapretDir, "bin", "winws2.exe");
        var luaBlobsPath = Path.Combine(zapretDir, "lua", "blobs.lua");

        if (!Directory.Exists(zapretDir) || !File.Exists(winws2Path) || !File.Exists(luaBlobsPath) || versionChanged || force)
        {
            ExtractZapretArchive(
                assembly,
                zapretDir,
                overwriteSystemLists: false,
                overwriteUserLists: false,
                preserveUtilsFlags: !force);
        }

        // 4. Heal any existing CR-only or BOM-corrupted list files without touching user content
        ListFileHelper.RepairAllListsInDirectory(activeListsDir);
        if (!string.Equals(Path.GetFullPath(activeListsDir), Path.GetFullPath(zapretListsDir), StringComparison.OrdinalIgnoreCase))
        {
            ListFileHelper.RepairAllListsInDirectory(zapretListsDir);
        }

        // 5. Record upgrade-triggered list migration state for UI prompt
        string lastSeen = SettingsManager.Instance.LastSeenVersion ?? "";
        string previousVersion = !string.IsNullOrWhiteSpace(savedVersion) &&
                                 !string.Equals(savedVersion, currentVersion, StringComparison.OrdinalIgnoreCase)
            ? savedVersion
            : (!string.IsNullOrWhiteSpace(lastSeen) &&
               !string.Equals(lastSeen, currentVersion, StringComparison.OrdinalIgnoreCase)
                ? lastSeen
                : "");

        if (!force && hadExistingLists && (!string.IsNullOrEmpty(previousVersion) || (versionChanged && versionFileExists)))
        {
            SettingsManager.Instance.PendingListsMigrationFromVersion = string.IsNullOrEmpty(previousVersion)
                ? "previous"
                : previousVersion;
            SettingsManager.Instance.PendingListsMigrationToVersion = currentVersion;
        }

        if (!string.Equals(lastSeen, currentVersion, StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(SettingsManager.Instance.PendingListsMigrationFromVersion))
        {
            SettingsManager.Instance.LastSeenVersion = currentVersion;
            SettingsManager.Save();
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

    private static string ReadZipEntryUtf8(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static void ExtractZapretArchive(
        Assembly assembly,
        string zapretDir,
        bool overwriteSystemLists,
        bool overwriteUserLists = false,
        bool preserveUtilsFlags = true)
    {
        using var stream = assembly.GetManifestResourceStream(EmbeddedZapretResource);
        if (stream == null) return;

        string zapretPrefix = Path.GetFullPath(zapretDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        using var archive = new ZipArchive(stream);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;

            var normalizedEntry = entry.FullName.Replace('\\', '/').TrimStart('/');
            var destPath = Path.GetFullPath(Path.Combine(zapretDir, normalizedEntry.Replace('/', Path.DirectorySeparatorChar)));
            if (!destPath.StartsWith(zapretPrefix, StringComparison.OrdinalIgnoreCase)) continue;

            var fileName = Path.GetFileName(destPath);
            bool isListEntry = normalizedEntry.StartsWith("lists/", StringComparison.OrdinalIgnoreCase);
            bool isUserList = ListFileHelper.IsUserListFileName(fileName);

            if (isListEntry && File.Exists(destPath))
            {
                if (isUserList ? !overwriteUserLists : !overwriteSystemLists)
                    continue;
            }

            if (preserveUtilsFlags &&
                normalizedEntry.StartsWith("utils/", StringComparison.OrdinalIgnoreCase) &&
                fileName.EndsWith(".enabled", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(destPath))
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
                if (isListEntry && fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                {
                    var text = ReadZipEntryUtf8(entry);
                    ListFileHelper.WriteNormalizedText(destPath, text);
                }
                else
                {
                    entry.ExtractToFile(destPath, true);
                }
            }
            catch { }
        }
    }

    public static PendingListsMigrationInfo? GetPendingListsMigration()
    {
        var fromVer = SettingsManager.Instance.PendingListsMigrationFromVersion;
        if (string.IsNullOrWhiteSpace(fromVer))
            return null;

        var toVer = string.IsNullOrWhiteSpace(SettingsManager.Instance.PendingListsMigrationToVersion)
            ? AppUpdateService.CurrentGuiVersion
            : SettingsManager.Instance.PendingListsMigrationToVersion;

        var targetListsDir = ZapretService.FindListsDirectory();
        var differingSystem = new List<string>();
        var existingUser = new List<string>();
        var differingUser = new List<string>();

        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream(EmbeddedZapretResource);
            if (stream == null)
                return null;

            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue;

                var normalized = entry.FullName.Replace('\\', '/').TrimStart('/');
                if (!normalized.StartsWith("lists/", StringComparison.OrdinalIgnoreCase)) continue;

                var fileName = Path.GetFileName(normalized);
                if (!fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(fileName, "autohostlist.txt", StringComparison.OrdinalIgnoreCase)) continue;

                string localPath = Path.Combine(targetListsDir, fileName);
                bool isUser = ListFileHelper.IsUserListFileName(fileName);
                bool existsLocally = File.Exists(localPath);

                bool differs;
                if (!existsLocally)
                {
                    differs = true;
                }
                else
                {
                    long localSize = 0;
                    try { localSize = new FileInfo(localPath).Length; } catch { }

                    if (localSize > Math.Max(entry.Length * 4L + 4096L, 262_144L))
                    {
                        differs = true;
                    }
                    else
                    {
                        string bundledText = ReadZipEntryUtf8(entry);
                        string localText = "";
                        try { localText = ListFileHelper.ReadNormalizedText(localPath); } catch { }
                        differs = !ListFileHelper.AreContentsEquivalent(localText, bundledText);
                    }
                }
                if (isUser)
                {
                    if (existsLocally && !existingUser.Contains(fileName, StringComparer.OrdinalIgnoreCase))
                        existingUser.Add(fileName);
                    if (differs)
                        differingUser.Add(fileName);
                }
                else if (differs)
                {
                    differingSystem.Add(fileName);
                }
            }

            if (Directory.Exists(targetListsDir))
            {
                foreach (var userFile in Directory.GetFiles(targetListsDir, "*-user.txt"))
                {
                    var name = Path.GetFileName(userFile);
                    if (!string.IsNullOrEmpty(name) && !existingUser.Contains(name, StringComparer.OrdinalIgnoreCase))
                        existingUser.Add(name);
                }
            }
        }
        catch
        {
            return null;
        }

        if (differingSystem.Count == 0 && differingUser.Count == 0)
        {
            SettingsManager.Instance.PendingListsMigrationFromVersion = "";
            SettingsManager.Instance.PendingListsMigrationToVersion = "";
            SettingsManager.Save();
            return null;
        }

        return new PendingListsMigrationInfo(
            fromVer,
            toVer,
            targetListsDir,
            differingSystem,
            existingUser,
            differingUser);
    }

    public static bool ApplyListsMigration(
        ListsMigrationAction action,
        out string? backupFolderPath,
        out string? error)
    {
        backupFolderPath = null;
        error = null;

        try
        {
            var targetListsDir = ZapretService.FindListsDirectory();
            Directory.CreateDirectory(targetListsDir);

            if (action != ListsMigrationAction.KeepAllExisting)
            {
                string backupRoot = Path.Combine(
                    GetAppDataRoot(),
                    "backups",
                    $"lists-before-v{AppUpdateService.CurrentGuiVersion}-{DateTime.Now:yyyyMMdd-HHmmss}");
                Directory.CreateDirectory(backupRoot);

                foreach (var existingFile in Directory.GetFiles(targetListsDir))
                {
                    var attrs = File.GetAttributes(existingFile);
                    if ((attrs & FileAttributes.ReparsePoint) != 0) continue;

                    var fileName = Path.GetFileName(existingFile);
                    if (string.IsNullOrEmpty(fileName)) continue;

                    File.Copy(existingFile, Path.Combine(backupRoot, fileName), overwrite: true);
                }

                backupFolderPath = backupRoot;
            }

            if (action == ListsMigrationAction.KeepAllExisting)
            {
                ListFileHelper.RepairAllListsInDirectory(targetListsDir);
            }
            else
            {
                bool replaceUser = action == ListsMigrationAction.ReplaceAllWithNew;
                var assembly = Assembly.GetExecutingAssembly();
                using var stream = assembly.GetManifestResourceStream(EmbeddedZapretResource)
                    ?? throw new InvalidOperationException($"Встроенный ресурс {EmbeddedZapretResource} не найден.");
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);

                string targetPrefix = Path.GetFullPath(targetListsDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;

                    var normalized = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (!normalized.StartsWith("lists/", StringComparison.OrdinalIgnoreCase)) continue;

                    var relInLists = normalized.Substring("lists/".Length);
                    if (string.IsNullOrEmpty(relInLists) || relInLists.Contains('/')) continue;

                    if (!replaceUser && ListFileHelper.IsUserListFileName(relInLists))
                        continue;

                    var destPath = Path.GetFullPath(Path.Combine(targetListsDir, relInLists));
                    if (!destPath.StartsWith(targetPrefix, StringComparison.OrdinalIgnoreCase)) continue;

                    if (relInLists.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    {
                        var text = ReadZipEntryUtf8(entry);
                        ListFileHelper.WriteNormalizedText(destPath, text);
                    }
                    else
                    {
                        entry.ExtractToFile(destPath, overwrite: true);
                    }
                }

                ListFileHelper.RepairAllListsInDirectory(targetListsDir);
            }

            SettingsManager.Instance.PendingListsMigrationFromVersion = "";
            SettingsManager.Instance.PendingListsMigrationToVersion = "";
            SettingsManager.Instance.LastSeenVersion = AppUpdateService.CurrentGuiVersion;
            SettingsManager.Save();

            var applyResult = ZapretService.ApplyListChangesToActiveBypass();
            ListsUpdatedExternally?.Invoke();

            if (!string.IsNullOrEmpty(applyResult.Error))
            {
                error = applyResult.Error;
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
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
        var activeListsDir = ZapretService.FindListsDirectory();

        // 2. Backup domain lists from active lists directory and zapret/lists
        var backupListFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void BackupDir(string dir)
        {
            if (!Directory.Exists(dir)) return;
            try
            {
                foreach (var file in Directory.GetFiles(dir, "*.txt"))
                {
                    var name = Path.GetFileName(file);
                    if (string.IsNullOrEmpty(name) || backupListFiles.ContainsKey(name)) continue;
                    try
                    {
                        backupListFiles[name] = ListFileHelper.ReadNormalizedText(file);
                    }
                    catch { }
                }
            }
            catch { }
        }

        BackupDir(activeListsDir);
        BackupDir(Path.Combine(zapretDir, "lists"));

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

        // 5. Restore domain lists without UTF-8 BOM and with CRLF
        if (backupListFiles.Count > 0)
        {
            var newListsDir = Path.Combine(zapretDir, "lists");
            Directory.CreateDirectory(newListsDir);

            foreach (var kvp in backupListFiles)
            {
                try
                {
                    var targetFile = Path.Combine(newListsDir, kvp.Key);
                    ListFileHelper.WriteNormalizedText(targetFile, kvp.Value);

                    if (!string.Equals(Path.GetFullPath(activeListsDir), Path.GetFullPath(newListsDir), StringComparison.OrdinalIgnoreCase))
                    {
                        var activeTarget = Path.Combine(activeListsDir, kvp.Key);
                        ListFileHelper.WriteNormalizedText(activeTarget, kvp.Value);
                    }
                }
                catch { }
            }
        }

        ServiceStagingManager.SyncListsIfServiceInstalled();
        ListsUpdatedExternally?.Invoke();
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
