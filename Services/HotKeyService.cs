using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Windows.System;

namespace ZapretMirrlyGUI.Services;

public record HotKeyRegistrationResult(bool Enabled, bool DpiOk, bool TgOk, bool AllOk, List<string> Conflicts);

public static class HotKeyService
{
    public const int WM_HOTKEY = 0x0312;

    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;

    private const int ERROR_HOTKEY_ALREADY_REGISTERED = 1409;

    public const int HOTKEY_ID_DPI = 0x9001;
    public const int HOTKEY_ID_TG = 0x9002;
    public const int HOTKEY_ID_ALL = 0x9003;

    public const string DefaultDpiShortcut = "Ctrl+Alt+Z";
    public const string DefaultTgShortcut = "Ctrl+Alt+X";
    public const string DefaultAllShortcut = "Ctrl+Alt+C";

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private static IntPtr _registeredHWnd = IntPtr.Zero;
    private static bool _suspended = false;
    private static AppSettings? _lastSettings;

    public static string ActiveDpiLabel { get; private set; } = DefaultDpiShortcut;
    public static string ActiveTgLabel { get; private set; } = DefaultTgShortcut;
    public static string ActiveAllLabel { get; private set; } = DefaultAllShortcut;

    public static event Action? OnToggleDpiHotKeyPressed;
    public static event Action? OnToggleTgHotKeyPressed;
    public static event Action? OnToggleAllHotKeyPressed;

    private static readonly Dictionary<string, uint> KeyNameToVk = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = 0x20,
        ["PageUp"] = 0x21,
        ["PageDown"] = 0x22,
        ["End"] = 0x23,
        ["Home"] = 0x24,
        ["Left"] = 0x25,
        ["Up"] = 0x26,
        ["Right"] = 0x27,
        ["Down"] = 0x28,
        ["Insert"] = 0x2D,
        ["Delete"] = 0x2E,
        ["Tab"] = 0x09,
        ["NumPad0"] = 0x60,
        ["NumPad1"] = 0x61,
        ["NumPad2"] = 0x62,
        ["NumPad3"] = 0x63,
        ["NumPad4"] = 0x64,
        ["NumPad5"] = 0x65,
        ["NumPad6"] = 0x66,
        ["NumPad7"] = 0x67,
        ["NumPad8"] = 0x68,
        ["NumPad9"] = 0x69,
        ["OemSemicolon"] = 0xBA,
        ["OemPlus"] = 0xBB,
        ["OemComma"] = 0xBC,
        ["OemMinus"] = 0xBD,
        ["OemPeriod"] = 0xBE,
        ["OemQuestion"] = 0xBF,
        ["OemTilde"] = 0xC0,
        ["OemOpenBrackets"] = 0xDB,
        ["OemPipe"] = 0xDC,
        ["OemCloseBrackets"] = 0xDD,
        ["OemQuotes"] = 0xDE,
        [";"] = 0xBA,
        ["="] = 0xBB,
        ["+"] = 0xBB,
        [","] = 0xBC,
        ["-"] = 0xBD,
        ["."] = 0xBE,
        ["/"] = 0xBF,
        ["`"] = 0xC0,
        ["~"] = 0xC0,
        ["["] = 0xDB,
        ["\\"] = 0xDC,
        ["]"] = 0xDD,
        ["'"] = 0xDE
    };

    private static readonly Dictionary<uint, string> VkToCanonicalName = new()
    {
        [0x20] = "Space",
        [0x21] = "PageUp",
        [0x22] = "PageDown",
        [0x23] = "End",
        [0x24] = "Home",
        [0x25] = "Left",
        [0x26] = "Up",
        [0x27] = "Right",
        [0x28] = "Down",
        [0x2D] = "Insert",
        [0x2E] = "Delete",
        [0x09] = "Tab",
        [0x60] = "NumPad0",
        [0x61] = "NumPad1",
        [0x62] = "NumPad2",
        [0x63] = "NumPad3",
        [0x64] = "NumPad4",
        [0x65] = "NumPad5",
        [0x66] = "NumPad6",
        [0x67] = "NumPad7",
        [0x68] = "NumPad8",
        [0x69] = "NumPad9",
        [0xBA] = ";",
        [0xBB] = "=",
        [0xBC] = ",",
        [0xBD] = "-",
        [0xBE] = ".",
        [0xBF] = "/",
        [0xC0] = "`",
        [0xDB] = "[",
        [0xDC] = "\\",
        [0xDD] = "]",
        [0xDE] = "'"
    };

    static HotKeyService()
    {
        for (uint vk = 0x41; vk <= 0x5A; vk++) // A-Z
        {
            string ch = ((char)vk).ToString(CultureInfo.InvariantCulture);
            KeyNameToVk[ch] = vk;
            VkToCanonicalName[vk] = ch;
        }
        for (uint vk = 0x30; vk <= 0x39; vk++) // 0-9
        {
            string ch = ((char)vk).ToString(CultureInfo.InvariantCulture);
            KeyNameToVk[ch] = vk;
            VkToCanonicalName[vk] = ch;
        }
        for (int f = 1; f <= 24; f++) // F1-F24
        {
            uint vk = (uint)(0x70 + (f - 1));
            string name = $"F{f}";
            KeyNameToVk[name] = vk;
            VkToCanonicalName[vk] = name;
        }
    }

    public static void RegisterGlobalHotKeys(IntPtr hWnd)
    {
        _ = RegisterFromSettings(hWnd, SettingsManager.Instance);
    }

    public static HotKeyRegistrationResult ReapplyCurrentSettings(AppSettings settings)
    {
        return RegisterFromSettings(_registeredHWnd, settings);
    }

    public static HotKeyRegistrationResult RegisterFromSettings(IntPtr hWnd, AppSettings settings)
    {
        _lastSettings = settings;
        if (hWnd != IntPtr.Zero)
            _registeredHWnd = hWnd;

        var conflicts = new List<string>();
        UnregisterIds(_registeredHWnd);

        ActiveDpiLabel = TryParseShortcut(settings.HotKeyToggleDpi, out _, out _, out var dpiNorm) ? dpiNorm : "";
        ActiveTgLabel = TryParseShortcut(settings.HotKeyToggleTg, out _, out _, out var tgNorm) ? tgNorm : "";
        ActiveAllLabel = TryParseShortcut(settings.HotKeyToggleAll, out _, out _, out var allNorm) ? allNorm : "";

        if (!settings.HotKeysEnabled || _registeredHWnd == IntPtr.Zero || _suspended)
            return new HotKeyRegistrationResult(settings.HotKeysEnabled, true, true, true, conflicts);

        bool dpiOk = TryRegisterSlot(_registeredHWnd, HOTKEY_ID_DPI, settings.HotKeyToggleDpi, "DPI", conflicts);
        bool tgOk = TryRegisterSlot(_registeredHWnd, HOTKEY_ID_TG, settings.HotKeyToggleTg, "Telegram Proxy", conflicts);
        bool allOk = TryRegisterSlot(_registeredHWnd, HOTKEY_ID_ALL, settings.HotKeyToggleAll, "DPI + Telegram", conflicts);

        return new HotKeyRegistrationResult(true, dpiOk, tgOk, allOk, conflicts);
    }

    public static void SuspendHotKeys()
    {
        _suspended = true;
        UnregisterIds(_registeredHWnd);
    }

    public static void ResumeHotKeys()
    {
        _suspended = false;
        if (_registeredHWnd != IntPtr.Zero)
            _ = RegisterFromSettings(_registeredHWnd, _lastSettings ?? SettingsManager.Instance);
    }

    public static void UnregisterGlobalHotKeys()
    {
        UnregisterIds(_registeredHWnd);
        _registeredHWnd = IntPtr.Zero;
    }

    public static bool ProcessWndProcMessage(uint uMsg, IntPtr wParam)
    {
        if (uMsg == WM_HOTKEY)
        {
            int hotkeyId = wParam.ToInt32();
            switch (hotkeyId)
            {
                case HOTKEY_ID_DPI:
                    OnToggleDpiHotKeyPressed?.Invoke();
                    return true;
                case HOTKEY_ID_TG:
                    OnToggleTgHotKeyPressed?.Invoke();
                    return true;
                case HOTKEY_ID_ALL:
                    OnToggleAllHotKeyPressed?.Invoke();
                    return true;
            }
        }
        return false;
    }

    public static bool TryParseShortcut(string? input, out uint modifiers, out uint vk, out string normalized)
    {
        modifiers = 0;
        vk = 0;
        normalized = "";

        if (string.IsNullOrWhiteSpace(input))
            return false;

        var parts = input.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return false;

        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= MOD_CONTROL;
                continue;
            }
            if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Menu", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= MOD_ALT;
                continue;
            }
            if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= MOD_SHIFT;
                continue;
            }
            if (part.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Windows", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= MOD_WIN;
                continue;
            }

            if (vk != 0 || !KeyNameToVk.TryGetValue(part, out uint parsedVk))
                return false;

            vk = parsedVk;
        }

        if (vk == 0)
            return false;

        bool isFunctionKey = vk >= 0x70 && vk <= 0x87;
        if (modifiers == 0 && !isFunctionKey)
            return false;

        normalized = FormatShortcut(modifiers, vk);
        return !string.IsNullOrEmpty(normalized);
    }

    public static string FormatShortcut(uint modifiers, uint vk)
    {
        if (!VkToCanonicalName.TryGetValue(vk, out var keyName))
            return "";

        var sb = new StringBuilder();
        if ((modifiers & MOD_CONTROL) != 0) sb.Append("Ctrl+");
        if ((modifiers & MOD_ALT) != 0) sb.Append("Alt+");
        if ((modifiers & MOD_SHIFT) != 0) sb.Append("Shift+");
        if ((modifiers & MOD_WIN) != 0) sb.Append("Win+");
        sb.Append(keyName);
        return sb.ToString();
    }

    public static bool TryFormatFromVirtualKey(bool ctrl, bool alt, bool shift, bool win, VirtualKey key, out string normalized)
    {
        normalized = "";
        if (key == VirtualKey.Control || key == VirtualKey.LeftControl || key == VirtualKey.RightControl ||
            key == VirtualKey.Menu || key == VirtualKey.LeftMenu || key == VirtualKey.RightMenu ||
            key == VirtualKey.Shift || key == VirtualKey.LeftShift || key == VirtualKey.RightShift ||
            key == VirtualKey.LeftWindows || key == VirtualKey.RightWindows ||
            key == VirtualKey.Escape || key == VirtualKey.Back || key == VirtualKey.Enter)
        {
            return false;
        }

        uint vk = (uint)key;
        if (!VkToCanonicalName.ContainsKey(vk))
        {
            vk = key switch
            {
                (VirtualKey)186 => 0xBA,
                (VirtualKey)187 => 0xBB,
                (VirtualKey)188 => 0xBC,
                (VirtualKey)189 => 0xBD,
                (VirtualKey)190 => 0xBE,
                (VirtualKey)191 => 0xBF,
                (VirtualKey)192 => 0xC0,
                (VirtualKey)219 => 0xDB,
                (VirtualKey)220 => 0xDC,
                (VirtualKey)221 => 0xDD,
                (VirtualKey)222 => 0xDE,
                _ => 0
            };
        }

        if (vk == 0 || !VkToCanonicalName.ContainsKey(vk))
            return false;

        uint modifiers = 0;
        if (ctrl) modifiers |= MOD_CONTROL;
        if (alt) modifiers |= MOD_ALT;
        if (shift) modifiers |= MOD_SHIFT;
        if (win) modifiers |= MOD_WIN;

        bool isFunctionKey = vk >= 0x70 && vk <= 0x87;
        if (modifiers == 0 && !isFunctionKey)
            return false;

        normalized = FormatShortcut(modifiers, vk);
        return !string.IsNullOrEmpty(normalized);
    }

    private static bool TryRegisterSlot(IntPtr hWnd, int id, string? shortcut, string slotLabel, List<string> conflicts)
    {
        if (string.IsNullOrWhiteSpace(shortcut))
            return true;

        if (!TryParseShortcut(shortcut, out uint modifiers, out uint vk, out var normalized))
        {
            conflicts.Add($"{slotLabel} ({shortcut})");
            return false;
        }

        try
        {
            if (RegisterHotKey(hWnd, id, modifiers | MOD_NOREPEAT, vk))
                return true;

            int err = Marshal.GetLastWin32Error();
            conflicts.Add(err == ERROR_HOTKEY_ALREADY_REGISTERED
                ? $"{slotLabel}: {normalized}"
                : $"{slotLabel}: {normalized} (#{err})");
            return false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[HotKeyService] Error registering {normalized}: {ex.Message}");
            conflicts.Add($"{slotLabel}: {normalized}");
            return false;
        }
    }

    private static void UnregisterIds(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return;
        try
        {
            UnregisterHotKey(hWnd, HOTKEY_ID_DPI);
            UnregisterHotKey(hWnd, HOTKEY_ID_TG);
            UnregisterHotKey(hWnd, HOTKEY_ID_ALL);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[HotKeyService] Error unregistering hotkeys: {ex.Message}");
        }
    }
}
