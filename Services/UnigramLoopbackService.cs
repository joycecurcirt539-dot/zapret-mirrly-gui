using System;
using System.Collections.Generic;
using System.Linq;

namespace ZapretMirrlyGUI.Services;

public record UnigramPackageLoopbackInfo(
    string PackageFamily,
    string DisplayName,
    string SidString,
    bool Exempt);

public record UnigramLoopbackReport(
    bool FirewallApiAvailable,
    IReadOnlyList<UnigramPackageLoopbackInfo> Packages,
    string? Error)
{
    public bool HasUnigram => Packages.Count > 0;
    public bool AllExempt => Packages.Count == 0 || Packages.All(p => p.Exempt);
    public bool NeedsExemption => HasUnigram && !AllExempt;
}

/// <summary>
/// Inspects and grants Windows AppContainer LoopbackExempt rules for Unigram (MSIX / UWP)
/// via <see cref="UnigramLoopbackCore"/> without locale-fragile console parsing.
/// </summary>
public static class UnigramLoopbackService
{
    public static bool IsUnigramPackage(string? name, string? displayName, string? packageFull) =>
        UnigramLoopbackCore.IsUnigramPackage(name, displayName, packageFull);

    public static UnigramLoopbackReport Inspect()
    {
        var core = UnigramLoopbackCore.Inspect();
        var mapped = core.Packages
            .Select(p => new UnigramPackageLoopbackInfo(p.PackageFamily, p.DisplayName, p.SidString, p.Exempt))
            .ToList();
        return new UnigramLoopbackReport(core.FirewallApiAvailable, mapped, core.Error);
    }

    public static bool EnsureLoopbackExempt(out string detail)
    {
        var res = UnigramLoopbackCore.EnsureExempt();
        switch (res.Outcome)
        {
            case UnigramEnsureOutcome.InspectError:
                detail = $"Unigram loopback check skipped: {res.ErrorMessage}";
                return false;
            case UnigramEnsureOutcome.NoUnigram:
                detail = LocalizationService.T(
                    "Пакет Unigram UWP в системе не обнаружен.",
                    "Unigram UWP package is not installed.");
                return true;
            case UnigramEnsureOutcome.AlreadyExempt:
                detail = LocalizationService.T(
                    $"Доступ Unigram UWP к localhost уже разрешён ({res.PackageCount}).",
                    $"Unigram UWP localhost loopback already enabled ({res.PackageCount}).");
                return true;
            case UnigramEnsureOutcome.Granted:
                detail = LocalizationService.T(
                    $"Выдано исключение Windows AppContainer Loopback для Unigram ({res.PackageCount}).",
                    $"Granted Windows AppContainer LoopbackExempt for Unigram ({res.PackageCount}).");
                return true;
            default:
                detail = LocalizationService.T(
                    $"Не удалось автоматически выдать LoopbackExempt для Unigram (Win32={res.Win32Error}).",
                    $"Failed to apply LoopbackExempt for Unigram automatically (Win32={res.Win32Error}).");
                return false;
        }
    }
}
