using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace ZapretMirrlyGUI.Setup;

internal static class SystemChecks
{
    public const int MinSupportedBuild = 17763; // Windows 10 1809
    private const string OfficialVcRedistX64Url = "https://aka.ms/vs/17/release/vc_redist.x64.exe";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OSVERSIONINFOEXW
    {
        public int dwOSVersionInfoSize;
        public int dwMajorVersion;
        public int dwMinorVersion;
        public int dwBuildNumber;
        public int dwPlatformId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szCSDVersion;
        public ushort wServicePackMajor;
        public ushort wServicePackMinor;
        public ushort wSuiteMask;
        public byte wProductType;
        public byte wReserved;
    }

    [DllImport("ntdll.dll", SetLastError = true)]
    private static extern int RtlGetVersion(ref OSVERSIONINFOEXW versionInfo);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_DATA
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, IntPtr pWVTData);

    public sealed class PreflightReport
    {
        public bool Is64BitOs { get; }
        public int OsMajor { get; }
        public int OsMinor { get; }
        public int OsBuild { get; }
        public bool IsOsSupported { get; }
        public bool HasVcRedistX64 { get; }
        public bool IsBfeRunning { get; }

        public PreflightReport(
            bool is64BitOs,
            int osMajor,
            int osMinor,
            int osBuild,
            bool isOsSupported,
            bool hasVcRedistX64,
            bool isBfeRunning)
        {
            Is64BitOs = is64BitOs;
            OsMajor = osMajor;
            OsMinor = osMinor;
            OsBuild = osBuild;
            IsOsSupported = isOsSupported;
            HasVcRedistX64 = hasVcRedistX64;
            IsBfeRunning = isBfeRunning;
        }
    }

    public static PreflightReport InspectSystem()
    {
        var osv = new OSVERSIONINFOEXW { dwOSVersionInfoSize = Marshal.SizeOf<OSVERSIONINFOEXW>() };
        int major = 0, minor = 0, build = 0;
        if (RtlGetVersion(ref osv) == 0)
        {
            major = osv.dwMajorVersion;
            minor = osv.dwMinorVersion;
            build = osv.dwBuildNumber;
        }
        else
        {
            var v = Environment.OSVersion.Version;
            major = v.Major;
            minor = v.Minor;
            build = v.Build;
        }

        bool is64 = Environment.Is64BitOperatingSystem;
        bool osSupported = is64 && major >= 10 && build >= MinSupportedBuild;
        bool hasVc = IsVcRedistX64Installed();
        bool bfeRunning = IsServiceRunning("BFE");

        return new PreflightReport(is64, major, minor, build, osSupported, hasVc, bfeRunning);
    }

    public static bool IsVcRedistX64Installed()
    {
        try
        {
            using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                .OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64");
            if (key == null) return false;

            int installed = Convert.ToInt32(key.GetValue("Installed", 0));
            if (installed != 1) return false;

            string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            return File.Exists(Path.Combine(sys32, "vcruntime140.dll")) &&
                   File.Exists(Path.Combine(sys32, "vcruntime140_1.dll")) &&
                   File.Exists(Path.Combine(sys32, "msvcp140.dll"));
        }
        catch
        {
            return false;
        }
    }

    public static bool IsServiceRunning(string serviceName)
    {
        try
        {
            using var sc = new ServiceController(serviceName);
            return sc.Status == ServiceControllerStatus.Running;
        }
        catch
        {
            return false;
        }
    }

    public static (bool IsValid, string? ErrorMessage, string? WarningMessage) ValidateInstallPath(string rawPath, bool ru)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return (false, ru ? "Укажите каталог установки." : "Please specify an installation folder.", null);
        }

        string full;
        try
        {
            full = Path.GetFullPath(rawPath.Trim()).TrimEnd('\\', '/');
        }
        catch (Exception ex)
        {
            return (false, ru ? $"Некорректный путь: {ex.Message}" : $"Invalid path: {ex.Message}", null);
        }

        string root = (Path.GetPathRoot(full) ?? "").TrimEnd('\\', '/');
        if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
        {
            return (false, ru ? "Нельзя устанавливать в корень диска. Выберите подпапку." : "Cannot install directly to drive root. Choose a subfolder.", null);
        }

        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\', '/');
        string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles).TrimEnd('\\', '/');
        string progFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86).TrimEnd('\\', '/');
        if (full.Equals(winDir, StringComparison.OrdinalIgnoreCase) ||
            full.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase) ||
            full.Equals(progFiles, StringComparison.OrdinalIgnoreCase) ||
            full.Equals(progFilesX86, StringComparison.OrdinalIgnoreCase))
        {
            return (false, ru ? "Нельзя устанавливать в системную папку напрямую." : "Cannot install directly into a system folder.", null);
        }

        string? warn = null;
        if (HasCyrillic(full))
        {
            warn = ru
                ? "Путь содержит кириллицу — winws2/WinDivert могут работать нестабильно."
                : "Path contains Cyrillic characters — winws2/WinDivert may fail.";
        }
        else if (full.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            warn = ru
                ? "Не рекомендуется устанавливать внутрь папки OneDrive."
                : "Installing inside OneDrive is not recommended.";
        }

        return (true, null, warn);
    }

    private static bool HasCyrillic(string s)
    {
        foreach (char c in s)
        {
            if (c >= '\u0400' && c <= '\u04FF') return true;
        }
        return false;
    }

    public static async Task<(bool Ok, string Message)> DownloadAndInstallVcRedistAsync(
        bool ru,
        IProgress<(string Status, double Progress)> progress,
        CancellationToken ct)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"ZapretMirrlySetup_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string installerPath = Path.Combine(tempDir, "vc_redist.x64.exe");

        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            progress.Report((ru ? "Загрузка Microsoft Visual C++ 2015-2022 (x64)..." : "Downloading Microsoft Visual C++ 2015-2022 (x64)...", 12));

            using var handler = new HttpClientHandler
            {
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5
            };
            using var http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromMinutes(3)
            };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretMirrlyGUI-Setup/2.1.1");

            using (var resp = await http.GetAsync(OfficialVcRedistX64Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                using var src = await resp.Content.ReadAsStreamAsync();
                using var dst = File.Create(installerPath);
                await src.CopyToAsync(dst, 81920, ct);
            }

            progress.Report((ru ? "Проверка цифровой подписи Microsoft..." : "Verifying Microsoft Authenticode signature...", 22));
            if (!VerifyMicrosoftAuthenticode(installerPath, out var signerInfo))
            {
                return (false, ru
                    ? $"Не прошла проверка цифровой подписи vc_redist.x64.exe ({signerInfo})."
                    : $"Authenticode signature check failed for vc_redist.x64.exe ({signerInfo}).");
            }

            progress.Report((ru ? "Установка Visual C++ Redistributable (x64)..." : "Installing Visual C++ Redistributable (x64)...", 28));
            var psi = new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/install /quiet /norestart",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null)
            {
                return (false, ru ? "Не удалось запустить vc_redist.x64.exe." : "Failed to launch vc_redist.x64.exe.");
            }

            await Task.Run(() => proc.WaitForExit(), ct);
            int code = proc.ExitCode;
            // 0 = success, 3010 = reboot required, 1638 = newer version already installed
            if (code == 0 || code == 3010 || code == 1638)
            {
                return (true, code == 3010
                    ? (ru ? "Visual C++ x64 установлен (может потребоваться перезагрузка)." : "Visual C++ x64 installed (reboot may be required).")
                    : (ru ? "Visual C++ x64 успешно установлен." : "Visual C++ x64 installed."));
            }

            return (false, ru
                ? $"Установка VC++ завершилась с кодом {code}."
                : $"VC++ installation exited with code {code}.");
        }
        catch (Exception ex)
        {
            return (false, ru
                ? $"Ошибка загрузки или установки VC++ x64: {ex.Message}"
                : $"Failed to download or install VC++ x64: {ex.Message}");
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
            catch { }
        }
    }

    private static bool VerifyMicrosoftAuthenticode(string filePath, out string detail)
    {
        detail = "";
        try
        {
            var actionGuid = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            var fileInfo = new WINTRUST_FILE_INFO
            {
                cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
                pcwszFilePath = filePath
            };

            IntPtr pFileInfo = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
            IntPtr pWinTrustData = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_DATA>());
            try
            {
                Marshal.StructureToPtr(fileInfo, pFileInfo, false);
                var wtData = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
                    dwUIChoice = 2, // WTD_UI_NONE
                    fdwRevocationChecks = 0, // WTD_REVOKE_NONE
                    dwUnionChoice = 1, // WTD_CHOICE_FILE
                    pFile = pFileInfo,
                    dwStateAction = 1, // WTD_STATEACTION_VERIFY
                    dwProvFlags = 0x00000080 // WTD_CACHE_ONLY_URL_RETRIEVAL
                };
                Marshal.StructureToPtr(wtData, pWinTrustData, false);
                int status = WinVerifyTrust(IntPtr.Zero, actionGuid, pWinTrustData);

                wtData.dwStateAction = 2; // WTD_STATEACTION_CLOSE
                Marshal.StructureToPtr(wtData, pWinTrustData, false);
                _ = WinVerifyTrust(IntPtr.Zero, actionGuid, pWinTrustData);

                if (status != 0)
                {
                    detail = $"WinVerifyTrust=0x{status:X8}";
                    return false;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(pFileInfo);
                Marshal.FreeHGlobal(pWinTrustData);
            }

            var cert = X509Certificate.CreateFromSignedFile(filePath);
            string subject = cert.Subject ?? "";
            if (subject.IndexOf("Microsoft Corporation", StringComparison.OrdinalIgnoreCase) < 0)
            {
                detail = $"Unexpected signer: {subject}";
                return false;
            }

            detail = subject;
            return true;
        }
        catch (Exception ex)
        {
            detail = ex.Message;
            return false;
        }
    }
}
