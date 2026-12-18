using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ZapretMirrlyGUI.Services;

internal sealed class UnigramPackageInfo
{
    public string PackageFamily { get; }
    public string DisplayName { get; }
    public string SidString { get; }
    public bool Exempt { get; }

    public UnigramPackageInfo(string packageFamily, string displayName, string sidString, bool exempt)
    {
        PackageFamily = packageFamily;
        DisplayName = displayName;
        SidString = sidString;
        Exempt = exempt;
    }
}

internal enum UnigramEnsureOutcome
{
    NoUnigram,
    AlreadyExempt,
    Granted,
    InspectError,
    ApplyFailed
}

internal sealed class UnigramCoreReport
{
    public bool FirewallApiAvailable { get; }
    public IReadOnlyList<UnigramPackageInfo> Packages { get; }
    public string? Error { get; }

    public UnigramCoreReport(bool firewallApiAvailable, IReadOnlyList<UnigramPackageInfo> packages, string? error)
    {
        FirewallApiAvailable = firewallApiAvailable;
        Packages = packages;
        Error = error;
    }
}

internal sealed class UnigramEnsureResult
{
    public UnigramEnsureOutcome Outcome { get; }
    public int PackageCount { get; }
    public uint Win32Error { get; }
    public string? ErrorMessage { get; }

    public UnigramEnsureResult(UnigramEnsureOutcome outcome, int packageCount, uint win32Error, string? errorMessage)
    {
        Outcome = outcome;
        PackageCount = packageCount;
        Win32Error = win32Error;
        ErrorMessage = errorMessage;
    }
}

/// <summary>
/// Shared FirewallAPI.dll AppContainer LoopbackExempt helper compiled by both WinUI 3 (.NET 10)
/// and WPF Setup (net472) without locale-fragile CheckNetIsolation stdout parsing.
/// </summary>
internal static class UnigramLoopbackCore
{
    private const uint ErrorSuccess = 0;
    private const string AppModelFamiliesKey =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Families";

    [StructLayout(LayoutKind.Sequential)]
    private struct SID_AND_ATTRIBUTES
    {
        public IntPtr Sid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INET_FIREWALL_AC_CAPABILITIES
    {
        public uint Count;
        public IntPtr Capabilities;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INET_FIREWALL_AC_BINARIES
    {
        public uint Count;
        public IntPtr Binaries;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INET_FIREWALL_APP_CONTAINER
    {
        public IntPtr AppContainerSid;
        public IntPtr UserSid;
        public IntPtr AppContainerName;
        public IntPtr DisplayName;
        public IntPtr Description;
        public INET_FIREWALL_AC_CAPABILITIES Capabilities;
        public INET_FIREWALL_AC_BINARIES Binaries;
        public IntPtr WorkingDirectory;
        public IntPtr PackageFullName;
    }

    [DllImport("FirewallAPI.dll", SetLastError = true)]
    private static extern uint NetworkIsolationEnumAppContainers(
        uint Flags,
        out uint pdwNumPublicAppCs,
        out IntPtr ppPublicAppCs);

    [DllImport("FirewallAPI.dll", SetLastError = true)]
    private static extern uint NetworkIsolationFreeAppContainers(IntPtr pPublicAppCs);

    [DllImport("FirewallAPI.dll", SetLastError = true)]
    private static extern uint NetworkIsolationGetAppContainerConfig(
        out uint pdwNumPublicAppCs,
        out IntPtr appContainerSids);

    [DllImport("FirewallAPI.dll", SetLastError = true)]
    private static extern uint NetworkIsolationSetAppContainerConfig(
        uint dwNumPublicAppCs,
        [In] SID_AND_ATTRIBUTES[] appContainerSids);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ConvertSidToStringSidW(IntPtr pSid, out IntPtr stringSid);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ConvertStringSidToSidW(string stringSid, out IntPtr pSid);

    [DllImport("advapi32.dll")]
    private static extern bool EqualSid(IntPtr pSid1, IntPtr pSid2);

    [DllImport("advapi32.dll")]
    private static extern IntPtr FreeSid(IntPtr pSid);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)]
    private static extern int DeriveAppContainerSidFromAppContainerName(string pszAppContainerName, out IntPtr ppsidAppContainerSid);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetProcessHeap();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool HeapFree(IntPtr hHeap, uint dwFlags, IntPtr lpMem);

    public static bool IsUnigramPackage(string? name, string? displayName, string? packageFull)
    {
        foreach (string? candidate in new[] { name, displayName, packageFull })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            string value = candidate!;
            if (value.IndexOf("unigram", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("38833ff26ba1d.unigram", StringComparison.OrdinalIgnoreCase) >= 0 ||
                value.IndexOf("telegrammessenger", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    public static UnigramCoreReport Inspect()
    {
        try
        {
            var exemptSids = ReadExemptSids();
            var bySid = new Dictionary<string, UnigramPackageInfo>(StringComparer.OrdinalIgnoreCase);

            uint rcEnum = NetworkIsolationEnumAppContainers(0, out uint acCount, out IntPtr acPtr);
            try
            {
                if (rcEnum == ErrorSuccess && acPtr != IntPtr.Zero && acCount > 0)
                {
                    int structSize = Marshal.SizeOf<INET_FIREWALL_APP_CONTAINER>();
                    for (uint i = 0; i < acCount; i++)
                    {
                        IntPtr itemPtr = IntPtr.Add(acPtr, (int)i * structSize);
                        var item = Marshal.PtrToStructure<INET_FIREWALL_APP_CONTAINER>(itemPtr);
                        string acName = Marshal.PtrToStringUni(item.AppContainerName) ?? "";
                        string dispName = Marshal.PtrToStringUni(item.DisplayName) ?? "";
                        string pkgFull = Marshal.PtrToStringUni(item.PackageFullName) ?? "";

                        if (!IsUnigramPackage(acName, dispName, pkgFull))
                            continue;

                        string? sidStr = SidPtrToString(item.AppContainerSid);
                        if (string.IsNullOrEmpty(sidStr))
                            continue;

                        string sid = sidStr!;
                        bool exempt = exemptSids.Contains(sid);
                        string pkg = !string.IsNullOrEmpty(acName) ? acName : pkgFull;
                        string disp = string.IsNullOrEmpty(dispName) ? "Unigram" : dispName;
                        bySid[sid] = new UnigramPackageInfo(pkg, disp, sid, exempt);
                    }
                }
            }
            finally
            {
                if (acPtr != IntPtr.Zero)
                    NetworkIsolationFreeAppContainers(acPtr);
            }

            foreach (var entry in EnumerateHkcuUnigramFamilies())
            {
                if (!bySid.ContainsKey(entry.SidString))
                {
                    bySid[entry.SidString] = new UnigramPackageInfo(
                        entry.Family,
                        "Unigram",
                        entry.SidString,
                        exemptSids.Contains(entry.SidString));
                }
            }

            var list = bySid.Values.OrderBy(p => p.PackageFamily, StringComparer.OrdinalIgnoreCase).ToList();
            return new UnigramCoreReport(true, list, null);
        }
        catch (Exception ex)
        {
            return new UnigramCoreReport(false, Array.Empty<UnigramPackageInfo>(), ex.Message);
        }
    }

    public static UnigramEnsureResult EnsureExempt()
    {
        var before = Inspect();
        if (!string.IsNullOrEmpty(before.Error))
            return new UnigramEnsureResult(UnigramEnsureOutcome.InspectError, 0, 0, before.Error);

        if (before.Packages.Count == 0)
            return new UnigramEnsureResult(UnigramEnsureOutcome.NoUnigram, 0, 0, null);

        if (before.Packages.All(p => p.Exempt))
            return new UnigramEnsureResult(UnigramEnsureOutcome.AlreadyExempt, before.Packages.Count, 0, null);

        uint rcGet = NetworkIsolationGetAppContainerConfig(out uint curCount, out IntPtr curPtr);
        var allocatedSids = new List<IntPtr>();
        uint rcSet = ErrorSuccess;

        try
        {
            if (rcGet != ErrorSuccess)
                return new UnigramEnsureResult(UnigramEnsureOutcome.ApplyFailed, before.Packages.Count, rcGet, $"NetworkIsolationGetAppContainerConfig error {rcGet}");

            int elemSize = Marshal.SizeOf<SID_AND_ATTRIBUTES>();
            var merged = new List<SID_AND_ATTRIBUTES>((int)curCount + before.Packages.Count);
            for (uint i = 0; i < curCount; i++)
            {
                IntPtr p = IntPtr.Add(curPtr, (int)i * elemSize);
                merged.Add(Marshal.PtrToStructure<SID_AND_ATTRIBUTES>(p));
            }

            foreach (var pkg in before.Packages.Where(p => !p.Exempt))
            {
                if (!ConvertStringSidToSidW(pkg.SidString, out IntPtr newSid) || newSid == IntPtr.Zero)
                    continue;

                bool exists = merged.Any(m => m.Sid != IntPtr.Zero && EqualSid(m.Sid, newSid));
                if (exists)
                {
                    LocalFree(newSid);
                }
                else
                {
                    allocatedSids.Add(newSid);
                    merged.Add(new SID_AND_ATTRIBUTES { Sid = newSid, Attributes = 0 });
                }
            }

            if (allocatedSids.Count > 0)
            {
                rcSet = NetworkIsolationSetAppContainerConfig((uint)merged.Count, merged.ToArray());
            }
        }
        finally
        {
            foreach (var sid in allocatedSids)
                LocalFree(sid);
            if (curPtr != IntPtr.Zero)
                HeapFree(GetProcessHeap(), 0, curPtr);
        }

        if (rcSet != ErrorSuccess)
        {
            foreach (var pkg in before.Packages.Where(p => !p.Exempt))
            {
                RunCheckNetIsolation(pkg.SidString);
            }
        }

        var after = Inspect();
        if (after.Packages.All(p => p.Exempt))
            return new UnigramEnsureResult(UnigramEnsureOutcome.Granted, after.Packages.Count, ErrorSuccess, null);

        return new UnigramEnsureResult(UnigramEnsureOutcome.ApplyFailed, after.Packages.Count, rcSet, null);
    }

    private static HashSet<string> ReadExemptSids()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        uint rc = NetworkIsolationGetAppContainerConfig(out uint count, out IntPtr ptr);
        try
        {
            if (rc == ErrorSuccess && ptr != IntPtr.Zero && count > 0)
            {
                int elemSize = Marshal.SizeOf<SID_AND_ATTRIBUTES>();
                for (uint i = 0; i < count; i++)
                {
                    IntPtr p = IntPtr.Add(ptr, (int)i * elemSize);
                    var entry = Marshal.PtrToStructure<SID_AND_ATTRIBUTES>(p);
                    string? sidStr = SidPtrToString(entry.Sid);
                    if (!string.IsNullOrEmpty(sidStr))
                        result.Add(sidStr!);
                }
            }
        }
        finally
        {
            if (ptr != IntPtr.Zero)
                HeapFree(GetProcessHeap(), 0, ptr);
        }
        return result;
    }

    private static IEnumerable<(string Family, string SidString)> EnumerateHkcuUnigramFamilies()
    {
        var found = new List<(string, string)>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(AppModelFamiliesKey);
            if (key == null) return found;

            foreach (string fam in key.GetSubKeyNames())
            {
                if (!IsUnigramPackage(fam, null, null)) continue;
                int hr = DeriveAppContainerSidFromAppContainerName(fam, out IntPtr sid);
                if (hr >= 0 && sid != IntPtr.Zero)
                {
                    try
                    {
                        string? sidStr = SidPtrToString(sid);
                        if (!string.IsNullOrEmpty(sidStr))
                            found.Add((fam, sidStr!));
                    }
                    finally
                    {
                        FreeSid(sid);
                    }
                }
            }
        }
        catch { }
        return found;
    }

    private static string? SidPtrToString(IntPtr pSid)
    {
        if (pSid == IntPtr.Zero) return null;
        if (!ConvertSidToStringSidW(pSid, out IntPtr pStr) || pStr == IntPtr.Zero)
            return null;
        try
        {
            return Marshal.PtrToStringUni(pStr)?.ToUpperInvariant();
        }
        finally
        {
            LocalFree(pStr);
        }
    }

    private static void RunCheckNetIsolation(string sid)
    {
        try
        {
            var psi = new ProcessStartInfo("CheckNetIsolation.exe", $"LoopbackExempt -a -p={sid}")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(4000);
        }
        catch { }
    }
}
