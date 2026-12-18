using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace ZapretMirrlyGUI.Services;

/// <summary>
/// Stages and cryptographically verifies Windows service binaries (winws2.exe, WinDivert, lua, lists)
/// inside a hardened %ProgramData% directory inaccessible for writes by non-admin users.
/// </summary>
public static class ServiceStagingManager
{
    private const string EmbeddedZapretResource = "ZapretMirrlyGUI.Assets.zapret.zip";

    private static readonly string[] RequiredRuntimeEntries =
    {
        "bin/winws2.exe",
        "bin/cygwin1.dll",
        "bin/WinDivert.dll",
        "bin/WinDivert64.sys"
    };

    public static string BaseDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "ZapretMirrlyGUI");

    public static string ServiceRoot => Path.Combine(BaseDir, "service");

    private static void AssertNotReparsePoint(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
            return;

        var attrs = File.GetAttributes(path);
        if ((attrs & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"Обнаружена символическая ссылка или junction в защищённом пути: {path}");
    }

    private static DirectorySecurity BuildHardenedDirectorySecurity()
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        security.AddAccessRule(new FileSystemAccessRule(
            systemSid,
            FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));

        security.AddAccessRule(new FileSystemAccessRule(
            adminsSid,
            FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));

        security.AddAccessRule(new FileSystemAccessRule(
            usersSid,
            FileSystemRights.ReadAndExecute,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));

        return security;
    }

    private static FileSecurity BuildHardenedFileSecurity()
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var adminsSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        security.AddAccessRule(new FileSystemAccessRule(
            systemSid,
            FileSystemRights.FullControl,
            AccessControlType.Allow));

        security.AddAccessRule(new FileSystemAccessRule(
            adminsSid,
            FileSystemRights.FullControl,
            AccessControlType.Allow));

        security.AddAccessRule(new FileSystemAccessRule(
            usersSid,
            FileSystemRights.ReadAndExecute,
            AccessControlType.Allow));

        return security;
    }

    public static void ApplyHardenedDirectoryAcl(string dirPath)
    {
        AssertNotReparsePoint(dirPath);
        var info = new DirectoryInfo(dirPath);
        info.SetAccessControl(BuildHardenedDirectorySecurity());
    }

    public static void ApplyHardenedFileAcl(string filePath)
    {
        AssertNotReparsePoint(filePath);
        var info = new FileInfo(filePath);
        info.SetAccessControl(BuildHardenedFileSecurity());
    }

    private static (Dictionary<string, string> CriticalHashes, HashSet<string> AllowedFakeBinHashes) ComputeEmbeddedManifestHashes()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(EmbeddedZapretResource)
            ?? throw new InvalidOperationException($"Встроенный ресурс {EmbeddedZapretResource} не найден.");

        var criticalHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var fakeBinHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;

            var normalized = entry.FullName.Replace('\\', '/').TrimStart('/');
            bool isCritical = RequiredRuntimeEntries.Contains(normalized, StringComparer.OrdinalIgnoreCase) ||
                              (normalized.StartsWith("lua/", StringComparison.OrdinalIgnoreCase) &&
                               normalized.EndsWith(".lua", StringComparison.OrdinalIgnoreCase));
            bool isFakeBin = normalized.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) &&
                             normalized.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);

            if (!isCritical && !isFakeBin) continue;

            using var entryStream = entry.Open();
            string sha256 = ComputeStreamSha256(entryStream);
            if (isCritical)
                criticalHashes[normalized] = sha256;
            if (isFakeBin)
                fakeBinHashes.Add(sha256);
        }

        foreach (var req in RequiredRuntimeEntries)
        {
            if (!criticalHashes.ContainsKey(req))
                throw new InvalidOperationException($"Во встроенном архиве отсутствует обязательный компонент: {req}");
        }

        return (criticalHashes, fakeBinHashes);
    }

    public static bool PrepareAndVerifyServiceDirectory(out string serviceRoot, out string error)
    {
        serviceRoot = ServiceRoot;
        error = "";

        try
        {
            AssertNotReparsePoint(BaseDir);
            AssertNotReparsePoint(ServiceRoot);

            Directory.CreateDirectory(BaseDir);
            ApplyHardenedDirectoryAcl(BaseDir);

            Directory.CreateDirectory(ServiceRoot);
            ApplyHardenedDirectoryAcl(ServiceRoot);

            var binDir = Path.Combine(ServiceRoot, "bin");
            var luaDir = Path.Combine(ServiceRoot, "lua");
            var listsDir = Path.Combine(ServiceRoot, "lists");

            foreach (var sub in new[] { binDir, luaDir, listsDir })
            {
                AssertNotReparsePoint(sub);
                Directory.CreateDirectory(sub);
                ApplyHardenedDirectoryAcl(sub);
            }

            // 1. Extract clean bin/* and lua/* directly from embedded zapret.zip
            var assembly = Assembly.GetExecutingAssembly();
            using (var stream = assembly.GetManifestResourceStream(EmbeddedZapretResource)
                ?? throw new InvalidOperationException($"Встроенный ресурс {EmbeddedZapretResource} не найден."))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false))
            {
                string serviceRootPrefix = Path.GetFullPath(ServiceRoot).TrimEnd(Path.DirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;

                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    var normalized = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (!normalized.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) &&
                        !normalized.StartsWith("lua/", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var destPath = Path.GetFullPath(Path.Combine(ServiceRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));
                    if (!destPath.StartsWith(serviceRootPrefix, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var parent = Path.GetDirectoryName(destPath)!;
                    AssertNotReparsePoint(parent);
                    Directory.CreateDirectory(parent);
                    AssertNotReparsePoint(destPath);

                    entry.ExtractToFile(destPath, overwrite: true);
                    ApplyHardenedFileAcl(destPath);
                }
            }

            // 2. Carry over active fake .bin selections only if SHA-256 matches embedded zapret.zip .bin assets
            var (_, allowedFakeBinHashes) = ComputeEmbeddedManifestHashes();
            var localBinDir = Path.Combine(ZapretService.FindZapretRoot(), "bin");
            foreach (var activeBin in new[] { "ACTIVE_DISCORD_UDP.bin", "ACTIVE_GAME_UDP.bin" })
            {
                var srcBin = Path.Combine(localBinDir, activeBin);
                if (!File.Exists(srcBin)) continue;
                if ((File.GetAttributes(srcBin) & FileAttributes.ReparsePoint) != 0) continue;

                string srcHash = ComputeFileSha256(srcBin);
                if (allowedFakeBinHashes.Contains(srcHash))
                {
                    var destBin = Path.Combine(binDir, activeBin);
                    AssertNotReparsePoint(destBin);
                    File.Copy(srcBin, destBin, overwrite: true);
                    ApplyHardenedFileAcl(destBin);
                }
            }

            // 3. Copy domain/ipset text lists into hardened lists/ directory
            CopyVerifiedListsInternal(listsDir);

            // 4. Final ACL lock across tree + SHA-256 verification
            ApplyHardenedTreeAcl(ServiceRoot);

            if (!VerifyServiceIntegrity(ServiceRoot, out error))
            {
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

    public static bool VerifyServiceIntegrity(string serviceRoot, out string error)
    {
        error = "";
        try
        {
            if (string.IsNullOrWhiteSpace(serviceRoot) || !Directory.Exists(serviceRoot))
            {
                error = "Каталог службы не существует.";
                return false;
            }

            AssertNotReparsePoint(BaseDir);
            AssertNotReparsePoint(serviceRoot);
            AssertNotReparsePoint(Path.Combine(serviceRoot, "bin"));
            AssertNotReparsePoint(Path.Combine(serviceRoot, "lua"));
            AssertNotReparsePoint(Path.Combine(serviceRoot, "lists"));

            var (criticalHashes, allowedFakeBinHashes) = ComputeEmbeddedManifestHashes();

            foreach (var kvp in criticalHashes)
            {
                var fullPath = Path.Combine(serviceRoot, kvp.Key.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(fullPath))
                {
                    error = $"Отсутствует обязательный файл службы: {kvp.Key}";
                    return false;
                }

                AssertNotReparsePoint(fullPath);
                string actualHash = ComputeFileSha256(fullPath);
                if (!string.Equals(actualHash, kvp.Value, StringComparison.OrdinalIgnoreCase))
                {
                    error = $"Нарушена целостность SHA-256 файла {kvp.Key}";
                    return false;
                }
            }

            var binDir = Path.Combine(serviceRoot, "bin");
            foreach (var binFile in Directory.GetFiles(binDir, "*.bin"))
            {
                AssertNotReparsePoint(binFile);
                string binHash = ComputeFileSha256(binFile);
                if (!allowedFakeBinHashes.Contains(binHash))
                {
                    error = $"Обнаружен нештатный bin-файл в каталоге службы: {Path.GetFileName(binFile)}";
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static void SyncListsIfServiceInstalled()
    {
        _ = SyncListsIfServiceInstalled(out _);
    }

    public static bool SyncListsIfServiceInstalled(out string? error)
    {
        error = null;
        try
        {
            if (!ZapretService.IsServiceInstalled()) return true;
            if (!Directory.Exists(ServiceRoot)) return true;

            var listsDir = Path.Combine(ServiceRoot, "lists");
            AssertNotReparsePoint(BaseDir);
            AssertNotReparsePoint(ServiceRoot);
            AssertNotReparsePoint(listsDir);

            Directory.CreateDirectory(listsDir);
            ApplyHardenedDirectoryAcl(listsDir);
            CopyVerifiedListsInternal(listsDir);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static void CleanupServiceDirectory()
    {
        try
        {
            if (!Directory.Exists(ServiceRoot)) return;
            AssertNotReparsePoint(BaseDir);
            AssertNotReparsePoint(ServiceRoot);
            Directory.Delete(ServiceRoot, recursive: true);
        }
        catch { }
    }

    private static void CopyVerifiedListsInternal(string targetListsDir)
    {
        var sourceListsDir = ZapretService.FindListsDirectory();
        if (Directory.Exists(sourceListsDir))
        {
            foreach (var srcFile in Directory.GetFiles(sourceListsDir, "*.txt"))
            {
                if ((File.GetAttributes(srcFile) & FileAttributes.ReparsePoint) != 0)
                    continue;

                var fileName = Path.GetFileName(srcFile);
                if (string.IsNullOrWhiteSpace(fileName)) continue;

                var destFile = Path.Combine(targetListsDir, fileName);
                AssertNotReparsePoint(destFile);
                ListFileHelper.RepairFileIfCorrupted(srcFile);
                File.Copy(srcFile, destFile, overwrite: true);
                ApplyHardenedFileAcl(destFile);
            }
        }

        if (SettingsManager.Instance.AutoHostlist)
        {
            var autoHostList = Path.Combine(targetListsDir, "autohostlist.txt");
            AssertNotReparsePoint(autoHostList);
            if (!File.Exists(autoHostList))
            {
                File.WriteAllText(autoHostList, "");
            }
            ApplyHardenedFileAcl(autoHostList);
        }
    }

    private static void ApplyHardenedTreeAcl(string rootDir)
    {
        ApplyHardenedDirectoryAcl(rootDir);
        foreach (var dir in Directory.GetDirectories(rootDir, "*", SearchOption.AllDirectories))
        {
            ApplyHardenedDirectoryAcl(dir);
        }
        foreach (var file in Directory.GetFiles(rootDir, "*", SearchOption.AllDirectories))
        {
            ApplyHardenedFileAcl(file);
        }
    }

    private static string ComputeFileSha256(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return ComputeStreamSha256(fs);
    }

    private static string ComputeStreamSha256(Stream stream)
    {
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }
}
