using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZapretMirrlyGUI.Services;

namespace ZapretMirrlyGUI.ViewModels;

public partial class ListMetadataItem : ObservableObject
{
    public string Id { get; set; } = "";
    [ObservableProperty] private string _displayName = "";
    public string FileName { get; set; } = "";
    [ObservableProperty] private string _description = "";
    public string IconData { get; set; } = "";
    public string DefaultValue { get; set; } = "";
}

public partial class ListsViewModel : ObservableObject
{
    private readonly List<ListMetadataItem> _listMetadata = new();
    private readonly Dictionary<string, string> _bufferedContent = new();
    private readonly Dictionary<string, string> _originalContent = new();

    [ObservableProperty]
    private ListMetadataItem? _activeItem;

    [ObservableProperty]
    private string _activeFileName = "";

    [ObservableProperty]
    private string _activeDescription = "";

    [ObservableProperty]
    private string _editorText = "";

    [ObservableProperty]
    private string _searchQuery = "";

    [ObservableProperty]
    private string _searchMatchInfo = "";

    [ObservableProperty]
    private string _statusInfo = "";

    [ObservableProperty]
    private bool _isModified = false;

    public List<ListMetadataItem> ListMetadata => _listMetadata;

    public ListsViewModel()
    {
        StatusInfo = LocalizationService.T("Загрузка списков...", "Loading lists...");
        InitializeListMetadata();
        LoadAllFilesFromDisk();

        if (_listMetadata.Count > 0)
        {
            ActiveItem = _listMetadata[0];
        }

        LocalizationService.LanguageChanged += RefreshLocalizedMetadata;
    }

    public void RefreshLocalizedMetadata()
    {
        foreach (var item in _listMetadata)
        {
            var (name, desc) = GetLocalizedItemCopy(item.Id);
            item.DisplayName = name;
            item.Description = desc;
        }
        if (ActiveItem != null)
            ActiveDescription = ActiveItem.Description;
        UpdateSearchMatchInfo();
        UpdateStatusInfo();
    }

    private static (string DisplayName, string Description) GetLocalizedItemCopy(string id)
    {
        return id switch
        {
            "user_bypass" => (
                LocalizationService.T("Мои домены", "My Domains"),
                LocalizationService.T("Пользовательский список доменов для обхода DPI (добавляется поверх системного list-general.txt).", "Custom domain list for DPI bypass (applied alongside system list-general.txt).")),
            "user_exclude" => (
                LocalizationService.T("Мои исключения", "My Exclusions"),
                LocalizationService.T("Пользовательские домены-исключения. Трафик к ним идет напрямую без вмешательства winws2.", "Custom excluded domains. Traffic to these goes direct without winws2 interference.")),
            "user_ipset_exclude" => (
                LocalizationService.T("Мои IP-исключения", "My IP Exclusions"),
                LocalizationService.T("Пользовательские IP/CIDR-подсети исключений для всех профилей, включая GameFilter.", "Custom IP/CIDR exclusions across all profiles including GameFilter.")),
            "system_bypass" => (
                LocalizationService.T("Обход (Системный)", "Bypass (System)"),
                LocalizationService.T("Общий системный список доменов Flowseal v2.0.0 для обхода блокировок и замедлений.", "Shared Flowseal v2.0.0 system domain list for DPI bypass.")),
            "google_bypass" => (
                LocalizationService.T("Google и YouTube", "Google & YouTube"),
                LocalizationService.T("Системный список доменов Google, YouTube и связанных CDN служб.", "System list for Google, YouTube, and related CDN services.")),
            "system_exclude" => (
                LocalizationService.T("Исключения (Системный)", "Exclusions (System)"),
                LocalizationService.T("Системный список исключений Flowseal. Трафик к этим доменам идет напрямую.", "Flowseal system exclusions list. Traffic to these domains goes direct.")),
            "ipset_all" => (
                LocalizationService.T("IPSet-список", "IPSet List"),
                LocalizationService.T("Список IP-адресов и CIDR-подсетей для режима IPSet.", "List of IP addresses and CIDR subnets for IPSet mode.")),
            _ => (
                LocalizationService.T("IP-исключения (Системный)", "IP Exclusions (System)"),
                LocalizationService.T("Системные исключения подсетей IP. Трафик к ним идет напрямую.", "System IP subnet exclusions. Traffic goes direct."))
        };
    }

    private void InitializeListMetadata()
    {
        var specs = new (string Id, string FileName, string IconData, string DefaultValue)[]
        {
            ("user_bypass", "list-general-user.txt", "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-6h2v6zm0-8h-2V7h2v2z", "# Never leave this file empty\ndomain.example.abc"),
            ("user_exclude", "list-exclude-user.txt", "M12 2C6.47 2 2 6.47 2 12s4.47 10 10 10 10-4.47 10-10S17.53 2 12 2zm5 11H7v-2h10v2z", "domain.example.abc"),
            ("user_ipset_exclude", "ipset-exclude-user.txt", "M22 13h-6v-2h6v2zm-2-9v4H2V4h18zm-2 3V5H4v2h14zm-16 7h10v-4H2v4zm2-3h2v2H4v-2z", "203.0.113.113/32"),
            ("system_bypass", "list-general.txt", "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zM11 19.93c-3.95-.49-7-3.85-7-7.93 0-.62.08-1.21.21-1.79L9 15v1c0 1.1.9 2 2 2v1.93zm6.9-2.54c-.26-.81-1-1.39-1.9-1.39h-1v-3c0-.55-.45-1-1-1H8v-2h2c.55 0 1-.45 1-1V7h2c1.1 0 2-.9 2-2v-.41c2.93 1.19 5 4.06 5 7.41 0 2.08-.8 3.97-2.1 5.39z", "youtube.com\ngoogle.com"),
            ("google_bypass", "list-google.txt", "M10 15l5.19-3L10 9v6m11.56-7.83c.13.47.22 1.1.28 1.9.07.8.1 1.49.1 2.09L22 12c0 2.19-.16 3.8-.44 4.83-.25.9-.83 1.48-1.73 1.73-.47.13-1.33.22-2.65.28-1.3.07-2.49.1-3.59.1L12 19c-4.19 0-6.8-.16-7.83-.44-.9-.25-1.48-.83-1.73-1.73-.13-.47-.22-1.1-.28-1.9-.07-.8-.1-1.49-.1-2.09L2 12c0-2.19.16-3.8.44-4.83.25-.9.83-1.48 1.73-1.73.47-.13 1.33-.22 2.65-.28 1.3-.07 2.49-.1 3.59-.1L12 5c4.19 0 6.8.16 7.83.44.9.25 1.48.83 1.73 1.73z", "youtube.com\ngooglevideo.com\nytimg.com"),
            ("system_exclude", "list-exclude.txt", "M12 2C6.47 2 2 6.47 2 12s4.47 10 10 10 10-4.47 10-10S17.53 2 12 2zm5 11H7v-2h10v2z", "gosuslugi.ru\nnalog.ru"),
            ("ipset_all", "ipset-all.txt", "M2 20h20v-4H2v4zm2-3h2v2H4v-2zM2 4v4h20V4H2zm4 3H4V5h2v2zm-4 7h20v-4H2v4zm2-3h2v2H4v-2z", "203.0.113.113/32"),
            ("system_ipset_exclude", "ipset-exclude.txt", "M22 13h-6v-2h6v2zm-2-9v4H2V4h18zm-2 3V5H4v2h14zm-16 7h10v-4H2v4zm2-3h2v2H4v-2zm-2 9h20v-4H2v4zm2-3h2v2H4v-2z", "192.168.0.0/16\n10.0.0.0/8")
        };

        foreach (var sp in specs)
        {
            var (name, desc) = GetLocalizedItemCopy(sp.Id);
            _listMetadata.Add(new ListMetadataItem
            {
                Id = sp.Id,
                DisplayName = name,
                FileName = sp.FileName,
                Description = desc,
                IconData = sp.IconData,
                DefaultValue = sp.DefaultValue
            });
        }
    }

    public void ReloadFromDisk()
    {
        LoadAllFilesFromDisk();
        if (ActiveItem != null && _bufferedContent.TryGetValue(ActiveItem.FileName, out var content))
        {
            EditorText = content;
            IsModified = false;
            UpdateStatusInfo();
        }
    }

    private void LoadAllFilesFromDisk()
    {
        PresetManager.EnsureUserListsExist();
        var listsDir = ZapretService.FindListsDirectory();
        Directory.CreateDirectory(listsDir);

        foreach (var item in _listMetadata)
        {
            var filePath = Path.Combine(listsDir, item.FileName);
            string content = "";

            try
            {
                if (File.Exists(filePath))
                {
                    content = File.ReadAllText(filePath, Encoding.UTF8);
                }
                else
                {
                    content = item.DefaultValue + Environment.NewLine;
                    File.WriteAllText(filePath, content, Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                content = $"Ошибка загрузки файла:\n{ex.Message}";
            }

            content = content.Replace("\r\n", "\n");
            _originalContent[item.FileName] = content;
            _bufferedContent[item.FileName] = content;
        }
    }

    partial void OnActiveItemChanged(ListMetadataItem? value)
    {
        if (value == null) return;

        ActiveFileName = value.FileName;
        ActiveDescription = value.Description;

        if (_bufferedContent.TryGetValue(value.FileName, out var content))
        {
            EditorText = content;
        }
        else
        {
            EditorText = "";
        }

        UpdateSearchMatchInfo();
        UpdateStatusInfo();
    }

    partial void OnEditorTextChanged(string value)
    {
        if (ActiveItem == null) return;

        string normalized = value.Replace("\r\n", "\n");
        _bufferedContent[ActiveItem.FileName] = normalized;

        string original = _originalContent.GetValueOrDefault(ActiveItem.FileName, "");
        IsModified = normalized != original;

        UpdateSearchMatchInfo();
        UpdateStatusInfo();
    }

    partial void OnSearchQueryChanged(string value)
    {
        UpdateSearchMatchInfo();
    }

    private void UpdateSearchMatchInfo()
    {
        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            SearchMatchInfo = "";
            return;
        }

        int matches = EditorText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Count(l => l.Contains(SearchQuery.Trim(), StringComparison.OrdinalIgnoreCase));
        SearchMatchInfo = matches > 0
            ? LocalizationService.T($"Найдено строк: {matches}", $"Matching lines: {matches}")
            : LocalizationService.T("Совпадений нет", "No matches");
    }

    public int FindFirstMatchIndex(out int length)
    {
        length = 0;
        if (string.IsNullOrWhiteSpace(SearchQuery)) return -1;
        string q = SearchQuery.Trim();
        int idx = EditorText.IndexOf(q, StringComparison.OrdinalIgnoreCase);
        if (idx >= 0) length = q.Length;
        return idx;
    }

    private void UpdateStatusInfo()
    {
        if (ActiveItem == null) return;

        var lines = EditorText.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        int lineCount = lines.Length;

        var listsDir = ZapretService.FindListsDirectory();
        var filePath = Path.Combine(listsDir, ActiveItem.FileName);

        long sizeBytes = File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
        string sizeDisplay = sizeBytes < 1024
            ? $"{sizeBytes} {LocalizationService.T("Б", "B")}"
            : $"{sizeBytes / 1024.0:F1} {LocalizationService.T("КБ", "KB")}";

        string stateText = IsModified
            ? LocalizationService.T("Есть несохранённые изменения", "Unsaved changes")
            : LocalizationService.T("Сохранено", "Saved");
        StatusInfo = LocalizationService.T(
            $"Записей: {lineCount}  •  Размер: {sizeDisplay}  •  {stateText}",
            $"Entries: {lineCount}  •  Size: {sizeDisplay}  •  {stateText}");
    }

    [RelayCommand]
    private void SaveCurrentFile()
    {
        if (ActiveItem == null) return;

        var listsDir = ZapretService.FindListsDirectory();
        var filePath = Path.Combine(listsDir, ActiveItem.FileName);

        try
        {
            string normalized = EditorText.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            File.WriteAllText(filePath, normalized, Encoding.UTF8);
            ServiceStagingManager.SyncListsIfServiceInstalled();

            _originalContent[ActiveItem.FileName] = EditorText.Replace("\r\n", "\n");
            IsModified = false;
            UpdateStatusInfo();
        }
        catch (Exception ex)
        {
            StatusInfo = LocalizationService.T($"Ошибка сохранения: {ex.Message}", $"Save error: {ex.Message}");
        }
    }

    [RelayCommand]
    private void ResetCurrentFile()
    {
        if (ActiveItem == null) return;

        if (_originalContent.TryGetValue(ActiveItem.FileName, out var original))
        {
            EditorText = original;
            IsModified = false;
            UpdateStatusInfo();
        }
    }

    [RelayCommand]
    private void OpenListsFolder()
    {
        try
        {
            var dir = ZapretService.FindListsDirectory();
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch { }
    }
}
