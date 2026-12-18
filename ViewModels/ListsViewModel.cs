using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using ZapretMirrlyGUI.Services;

namespace ZapretMirrlyGUI.ViewModels;

public sealed class LargeListRow
{
    public int SourceIndex { get; init; }
    public string LineNumberText { get; init; } = "";
    public string Text { get; init; } = "";
}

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
    public const int LargeListLineThreshold = 1500;
    public const int LargeListCharThreshold = 100_000;
    public const int LargeListPageSize = 500;

    private readonly List<ListMetadataItem> _listMetadata = new();
    private readonly Dictionary<string, string> _bufferedContent = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _originalContent = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> _diskFileSizes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _isLargeFileOnDisk = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _largeFileBuffers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _largeNonEmptyCount = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _modifiedLargeFiles = new(StringComparer.OrdinalIgnoreCase);

    private List<string> _allLargeLines = new();
    private List<int>? _filteredLargeIndices;
    private bool _suppressEditorChange = false;
    private CancellationTokenSource? _largeLoadCts;
    private CancellationTokenSource? _largeSearchCts;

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

    [ObservableProperty]
    private int _modifiedFilesCount = 0;

    [ObservableProperty]
    private bool _isLargeListMode = false;

    [ObservableProperty]
    private Visibility _normalEditorVisibility = Visibility.Visible;

    [ObservableProperty]
    private Visibility _largeEditorVisibility = Visibility.Collapsed;

    [ObservableProperty]
    private IReadOnlyList<LargeListRow> _displayedLargeRows = Array.Empty<LargeListRow>();

    [ObservableProperty]
    private string _largeListNotice = "";

    [ObservableProperty]
    private int _currentLargePage = 1;

    [ObservableProperty]
    private int _totalLargePages = 1;

    [ObservableProperty]
    private string _largePageInfo = "";

    [ObservableProperty]
    private bool _canGoPrevLargePage = false;

    [ObservableProperty]
    private bool _canGoNextLargePage = false;

    [ObservableProperty]
    private bool _isLoadingLargeList = false;

    [ObservableProperty]
    private Visibility _largeListLoadingVisibility = Visibility.Collapsed;

    public bool HasAnyModified => _listMetadata.Any(IsItemModified);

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

    public static bool ShouldUseLargeListMode(string? content)
    {
        if (string.IsNullOrEmpty(content))
            return false;
        if (content.Length > LargeListCharThreshold)
            return true;
        return ListFileHelper.CountNonEmptyLines(content) > LargeListLineThreshold;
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
        if (IsLargeListMode)
        {
            LargeListNotice = LocalizationService.T("Виртуализация (500/стр.)", "Virtualized (500/page)");
            LargePageInfo = LocalizationService.T($"Стр. {CurrentLargePage} / {TotalLargePages}", $"Page {CurrentLargePage} / {TotalLargePages}");
        }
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
        if (ActiveItem != null)
        {
            LoadActiveItemIntoEditor(ActiveItem);
        }
    }

    private bool IsItemModified(ListMetadataItem item)
    {
        if (_isLargeFileOnDisk.GetValueOrDefault(item.FileName, false) ||
            _largeFileBuffers.ContainsKey(item.FileName))
        {
            return _modifiedLargeFiles.Contains(item.FileName);
        }

        var current = _bufferedContent.GetValueOrDefault(item.FileName, "");
        var original = _originalContent.GetValueOrDefault(item.FileName, "");
        return !string.Equals(current, original, StringComparison.Ordinal);
    }

    private int CountModifiedFiles()
    {
        return _listMetadata.Count(IsItemModified);
    }

    private void LoadAllFilesFromDisk()
    {
        PresetManager.EnsureUserListsExist();
        var listsDir = ZapretService.FindListsDirectory();
        Directory.CreateDirectory(listsDir);

        _largeFileBuffers.Clear();
        _largeNonEmptyCount.Clear();
        _modifiedLargeFiles.Clear();
        _isLargeFileOnDisk.Clear();

        foreach (var item in _listMetadata)
        {
            var filePath = Path.Combine(listsDir, item.FileName);
            string content = "";

            try
            {
                if (File.Exists(filePath))
                {
                    long fileSize = new FileInfo(filePath).Length;
                    _diskFileSizes[item.FileName] = fileSize;

                    if (fileSize > LargeListCharThreshold)
                    {
                        // Defer reading multi-megabyte (e.g. 1M-line) lists until selected, on a background thread.
                        _isLargeFileOnDisk[item.FileName] = true;
                        _originalContent[item.FileName] = "";
                        _bufferedContent[item.FileName] = "";
                        continue;
                    }

                    _isLargeFileOnDisk[item.FileName] = false;
                    ListFileHelper.RepairFileIfCorrupted(filePath);
                    content = ListFileHelper.ReadNormalizedText(filePath);
                    _diskFileSizes[item.FileName] = new FileInfo(filePath).Length;
                }
                else
                {
                    _isLargeFileOnDisk[item.FileName] = false;
                    ListFileHelper.WriteNormalizedText(filePath, item.DefaultValue);
                    content = ListFileHelper.NormalizeLineEndingsToLf(item.DefaultValue);
                    _diskFileSizes[item.FileName] = File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
                }
            }
            catch (Exception ex)
            {
                _isLargeFileOnDisk[item.FileName] = false;
                content = $"Ошибка загрузки файла:\n{ex.Message}";
                _diskFileSizes[item.FileName] = 0;
            }

            _originalContent[item.FileName] = content;
            _bufferedContent[item.FileName] = content;
        }

        ModifiedFilesCount = 0;
        IsModified = false;
    }

    private static List<string> ParseLinesFromNormalized(string content, out int nonEmptyCount)
    {
        var lines = new List<string>();
        nonEmptyCount = 0;
        if (string.IsNullOrEmpty(content))
            return lines;

        ReadOnlySpan<char> span = content.AsSpan();
        int i = 0;
        while (i < span.Length)
        {
            int lineStart = i;
            while (i < span.Length && span[i] != '\n' && span[i] != '\r')
                i++;

            int len = i - lineStart;
            if (len > 0 || i < span.Length)
            {
                var lineSlice = span.Slice(lineStart, len);
                lines.Add(lineSlice.ToString());
                if (!lineSlice.IsWhiteSpace())
                    nonEmptyCount++;
            }

            if (i < span.Length)
            {
                if (span[i] == '\r' && i + 1 < span.Length && span[i + 1] == '\n')
                    i += 2;
                else
                    i++;
            }
        }

        return lines;
    }

    partial void OnActiveItemChanged(ListMetadataItem? value)
    {
        if (value == null) return;
        LoadActiveItemIntoEditor(value);
    }

    private void LoadActiveItemIntoEditor(ListMetadataItem value)
    {
        _largeLoadCts?.Cancel();
        _largeLoadCts?.Dispose();
        _largeLoadCts = null;

        _largeSearchCts?.Cancel();
        _largeSearchCts?.Dispose();
        _largeSearchCts = null;

        ActiveFileName = value.FileName;
        ActiveDescription = value.Description;

        string smallContent = _bufferedContent.GetValueOrDefault(value.FileName, "");
        bool useLarge = _isLargeFileOnDisk.GetValueOrDefault(value.FileName, false) ||
                        _largeFileBuffers.ContainsKey(value.FileName) ||
                        ShouldUseLargeListMode(smallContent);

        IsLargeListMode = useLarge;
        NormalEditorVisibility = useLarge ? Visibility.Collapsed : Visibility.Visible;
        LargeEditorVisibility = useLarge ? Visibility.Visible : Visibility.Collapsed;

        _suppressEditorChange = true;
        try
        {
            if (useLarge)
            {
                EditorText = "";
                LargeListNotice = LocalizationService.T("Виртуализация (500/стр.)", "Virtualized (500/page)");

                if (_largeFileBuffers.TryGetValue(value.FileName, out var cachedLines))
                {
                    IsLoadingLargeList = false;
                    LargeListLoadingVisibility = Visibility.Collapsed;
                    ApplyLoadedLargeLines(cachedLines);
                    return;
                }

                if (_isLargeFileOnDisk.GetValueOrDefault(value.FileName, false))
                {
                    StartLoadLargeFileAsync(value);
                    return;
                }

                // Buffer crossed threshold inside normal editor
                var parsed = ParseLinesFromNormalized(smallContent, out int nonEmpty);
                _largeFileBuffers[value.FileName] = parsed;
                _largeNonEmptyCount[value.FileName] = nonEmpty;
                _isLargeFileOnDisk[value.FileName] = true;
                if (!string.Equals(smallContent, _originalContent.GetValueOrDefault(value.FileName, ""), StringComparison.Ordinal))
                    _modifiedLargeFiles.Add(value.FileName);

                IsLoadingLargeList = false;
                LargeListLoadingVisibility = Visibility.Collapsed;
                ApplyLoadedLargeLines(parsed);
                return;
            }
            else
            {
                _allLargeLines = new List<string>();
                _filteredLargeIndices = null;
                DisplayedLargeRows = Array.Empty<LargeListRow>();
                IsLoadingLargeList = false;
                LargeListLoadingVisibility = Visibility.Collapsed;
                LargeListNotice = "";
                LargePageInfo = "";
                CurrentLargePage = 1;
                TotalLargePages = 1;
                CanGoPrevLargePage = false;
                CanGoNextLargePage = false;
                EditorText = smallContent;
            }
        }
        finally
        {
            _suppressEditorChange = false;
        }

        IsModified = IsItemModified(value);
        ModifiedFilesCount = CountModifiedFiles();
        UpdateSearchMatchInfo();
        UpdateStatusInfo();
    }

    private async void StartLoadLargeFileAsync(ListMetadataItem item)
    {
        var cts = new CancellationTokenSource();
        _largeLoadCts = cts;

        _allLargeLines = new List<string>();
        _filteredLargeIndices = null;
        DisplayedLargeRows = Array.Empty<LargeListRow>();
        CurrentLargePage = 1;
        TotalLargePages = 1;
        CanGoPrevLargePage = false;
        CanGoNextLargePage = false;
        LargePageInfo = "";
        IsLoadingLargeList = true;
        LargeListLoadingVisibility = Visibility.Visible;
        SearchMatchInfo = "";
        StatusInfo = LocalizationService.T("Загрузка большого списка...", "Loading large list...");

        var filePath = Path.Combine(ZapretService.FindListsDirectory(), item.FileName);

        try
        {
            var result = await Task.Run(() =>
            {
                cts.Token.ThrowIfCancellationRequested();
                ListFileHelper.RepairFileIfCorrupted(filePath);
                cts.Token.ThrowIfCancellationRequested();
                var lines = ListFileHelper.ReadAllLinesStreaming(filePath, out int nonEmpty);
                long size = File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
                return (lines, nonEmpty, size);
            }, cts.Token);

            if (cts.IsCancellationRequested || !ReferenceEquals(ActiveItem, item))
                return;

            _largeFileBuffers[item.FileName] = result.lines;
            _largeNonEmptyCount[item.FileName] = result.nonEmpty;
            _diskFileSizes[item.FileName] = result.size;

            IsLoadingLargeList = false;
            LargeListLoadingVisibility = Visibility.Collapsed;
            ApplyLoadedLargeLines(result.lines);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested || !ReferenceEquals(ActiveItem, item))
                return;

            IsLoadingLargeList = false;
            LargeListLoadingVisibility = Visibility.Collapsed;
            StatusInfo = LocalizationService.T($"Ошибка загрузки: {ex.Message}", $"Load error: {ex.Message}");
        }
    }

    private void ApplyLoadedLargeLines(List<string> lines)
    {
        _allLargeLines = lines;
        _filteredLargeIndices = null;
        CurrentLargePage = 1;

        if (!string.IsNullOrWhiteSpace(SearchQuery))
        {
            ScheduleLargeListFilterAsync(SearchQuery);
        }
        else
        {
            RenderCurrentLargePage();
        }
    }

    private void RenderCurrentLargePage()
    {
        if (ActiveItem == null || !IsLargeListMode)
            return;

        int totalCount = _filteredLargeIndices?.Count ?? _allLargeLines.Count;
        int totalPages = Math.Max(1, (totalCount + LargeListPageSize - 1) / LargeListPageSize);

        CurrentLargePage = Math.Clamp(CurrentLargePage, 1, totalPages);
        TotalLargePages = totalPages;
        CanGoPrevLargePage = CurrentLargePage > 1;
        CanGoNextLargePage = CurrentLargePage < TotalLargePages;
        LargePageInfo = LocalizationService.T(
            $"Стр. {CurrentLargePage} / {TotalLargePages}",
            $"Page {CurrentLargePage} / {TotalLargePages}");

        int start = (CurrentLargePage - 1) * LargeListPageSize;
        int take = Math.Min(LargeListPageSize, Math.Max(0, totalCount - start));

        var pageRows = new List<LargeListRow>(take);
        for (int offset = 0; offset < take; offset++)
        {
            int srcIdx = _filteredLargeIndices != null
                ? _filteredLargeIndices[start + offset]
                : (start + offset);

            pageRows.Add(new LargeListRow
            {
                SourceIndex = srcIdx,
                LineNumberText = (srcIdx + 1).ToString(),
                Text = _allLargeLines[srcIdx]
            });
        }

        DisplayedLargeRows = pageRows;
        IsModified = IsItemModified(ActiveItem);
        ModifiedFilesCount = CountModifiedFiles();
        UpdateSearchMatchInfo();
        UpdateStatusInfo();
    }

    [RelayCommand]
    private void FirstLargePage()
    {
        if (!IsLargeListMode || CurrentLargePage <= 1) return;
        CurrentLargePage = 1;
        RenderCurrentLargePage();
    }

    [RelayCommand]
    private void PrevLargePage()
    {
        if (!IsLargeListMode || CurrentLargePage <= 1) return;
        CurrentLargePage--;
        RenderCurrentLargePage();
    }

    [RelayCommand]
    private void NextLargePage()
    {
        if (!IsLargeListMode || CurrentLargePage >= TotalLargePages) return;
        CurrentLargePage++;
        RenderCurrentLargePage();
    }

    [RelayCommand]
    private void LastLargePage()
    {
        if (!IsLargeListMode || CurrentLargePage >= TotalLargePages) return;
        CurrentLargePage = TotalLargePages;
        RenderCurrentLargePage();
    }

    partial void OnEditorTextChanged(string value)
    {
        if (_suppressEditorChange || ActiveItem == null || IsLargeListMode)
            return;

        string normalized = ListFileHelper.NormalizeLineEndingsToLf(value);
        _bufferedContent[ActiveItem.FileName] = normalized;

        IsModified = IsItemModified(ActiveItem);
        ModifiedFilesCount = CountModifiedFiles();

        UpdateSearchMatchInfo();
        UpdateStatusInfo();
    }

    partial void OnSearchQueryChanged(string value)
    {
        if (IsLargeListMode)
        {
            if (IsLoadingLargeList)
                return;

            ScheduleLargeListFilterAsync(value);
        }
        else
        {
            UpdateSearchMatchInfo();
        }
    }

    private async void ScheduleLargeListFilterAsync(string query)
    {
        _largeSearchCts?.Cancel();
        _largeSearchCts?.Dispose();
        _largeSearchCts = null;

        if (string.IsNullOrWhiteSpace(query))
        {
            _filteredLargeIndices = null;
            CurrentLargePage = 1;
            RenderCurrentLargePage();
            return;
        }

        var cts = new CancellationTokenSource();
        _largeSearchCts = cts;
        var linesRef = _allLargeLines;
        string q = query.Trim();

        try
        {
            await Task.Delay(180, cts.Token);
            var matches = await Task.Run(() =>
            {
                var found = new List<int>();
                for (int i = 0; i < linesRef.Count; i++)
                {
                    if ((i & 4095) == 0)
                        cts.Token.ThrowIfCancellationRequested();

                    if (linesRef[i].Contains(q, StringComparison.OrdinalIgnoreCase))
                        found.Add(i);
                }
                return found;
            }, cts.Token);

            if (cts.IsCancellationRequested || !IsLargeListMode || !ReferenceEquals(_allLargeLines, linesRef))
                return;

            _filteredLargeIndices = matches;
            CurrentLargePage = 1;
            RenderCurrentLargePage();
        }
        catch (OperationCanceledException) { }
    }

    private void UpdateSearchMatchInfo()
    {
        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            SearchMatchInfo = "";
            return;
        }

        int matches = IsLargeListMode
            ? (_filteredLargeIndices?.Count ?? _allLargeLines.Count)
            : ListFileHelper.CountMatchingLines(EditorText, SearchQuery);
        SearchMatchInfo = matches > 0
            ? LocalizationService.T($"Найдено строк: {matches}", $"Matching lines: {matches}")
            : LocalizationService.T("Совпадений нет", "No matches");
    }

    public int FindMatchIndex(int startOffset, out int length)
    {
        length = 0;
        if (IsLargeListMode || string.IsNullOrWhiteSpace(SearchQuery))
            return -1;

        string q = SearchQuery.Trim();
        string text = EditorText ?? "";
        if (text.Length == 0)
            return -1;

        int safeStart = Math.Clamp(startOffset, 0, text.Length);
        int idx = text.IndexOf(q, safeStart, StringComparison.OrdinalIgnoreCase);
        if (idx < 0 && safeStart > 0)
            idx = text.IndexOf(q, 0, StringComparison.OrdinalIgnoreCase);

        if (idx >= 0)
            length = q.Length;
        return idx;
    }

    public LargeListRow? AddLargeListEntries(string? rawInput)
    {
        if (!IsLargeListMode || IsLoadingLargeList || ActiveItem == null || string.IsNullOrWhiteSpace(rawInput))
            return null;

        string normalized = ListFileHelper.NormalizeLineEndingsToLf(rawInput);
        var parts = normalized.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        int added = 0;
        string activeQuery = string.IsNullOrWhiteSpace(SearchQuery) ? "" : SearchQuery.Trim();

        foreach (var raw in parts)
        {
            var entry = raw.Trim();
            if (entry.Length == 0) continue;

            int newIndex = _allLargeLines.Count;
            _allLargeLines.Add(entry);
            _largeNonEmptyCount[ActiveItem.FileName] = _largeNonEmptyCount.GetValueOrDefault(ActiveItem.FileName, 0) + 1;
            _diskFileSizes[ActiveItem.FileName] = _diskFileSizes.GetValueOrDefault(ActiveItem.FileName, 0) + ListFileHelper.EstimateUtf8ByteCount(entry) + 2;

            if (_filteredLargeIndices != null &&
                (activeQuery.Length == 0 || entry.Contains(activeQuery, StringComparison.OrdinalIgnoreCase)))
            {
                _filteredLargeIndices.Add(newIndex);
            }

            added++;
        }

        if (added == 0)
            return null;

        _modifiedLargeFiles.Add(ActiveItem.FileName);
        CurrentLargePage = int.MaxValue;
        RenderCurrentLargePage();

        return DisplayedLargeRows.Count > 0 ? DisplayedLargeRows[^1] : null;
    }

    public void DeleteLargeListRow(int sourceIndex)
    {
        if (!IsLargeListMode || IsLoadingLargeList || ActiveItem == null)
            return;
        if (sourceIndex < 0 || sourceIndex >= _allLargeLines.Count)
            return;

        string removed = _allLargeLines[sourceIndex];
        _allLargeLines.RemoveAt(sourceIndex);

        if (!string.IsNullOrWhiteSpace(removed) &&
            _largeNonEmptyCount.TryGetValue(ActiveItem.FileName, out int prevNonEmpty) &&
            prevNonEmpty > 0)
        {
            _largeNonEmptyCount[ActiveItem.FileName] = prevNonEmpty - 1;
        }

        long removedBytes = ListFileHelper.EstimateUtf8ByteCount(removed) + 2;
        if (_diskFileSizes.TryGetValue(ActiveItem.FileName, out long prevBytes))
        {
            _diskFileSizes[ActiveItem.FileName] = Math.Max(0, prevBytes - removedBytes);
        }

        if (_filteredLargeIndices != null)
        {
            var updated = new List<int>(_filteredLargeIndices.Count);
            foreach (int idx in _filteredLargeIndices)
            {
                if (idx == sourceIndex) continue;
                updated.Add(idx > sourceIndex ? idx - 1 : idx);
            }
            _filteredLargeIndices = updated;
        }

        _modifiedLargeFiles.Add(ActiveItem.FileName);
        RenderCurrentLargePage();
    }

    private void UpdateStatusInfo()
    {
        if (ActiveItem == null) return;

        int lineCount = IsLargeListMode
            ? _largeNonEmptyCount.GetValueOrDefault(ActiveItem.FileName, _allLargeLines.Count)
            : ListFileHelper.CountNonEmptyLines(EditorText);

        long sizeBytes = (!IsLargeListMode && IsModified)
            ? ListFileHelper.EstimateUtf8ByteCount(EditorText)
            : _diskFileSizes.GetValueOrDefault(ActiveItem.FileName, 0);

        string sizeDisplay = sizeBytes < 1024
            ? $"{sizeBytes} {LocalizationService.T("Б", "B")}"
            : sizeBytes < 1024 * 1024
                ? $"{sizeBytes / 1024.0:F1} {LocalizationService.T("КБ", "KB")}"
                : $"{sizeBytes / (1024.0 * 1024.0):F2} {LocalizationService.T("МБ", "MB")}";

        string stateText;
        if (IsModified)
        {
            stateText = ModifiedFilesCount > 1
                ? LocalizationService.T($"Есть несохранённые изменения (файлов: {ModifiedFilesCount})", $"Unsaved changes ({ModifiedFilesCount} files)")
                : LocalizationService.T("Есть несохранённые изменения", "Unsaved changes");
        }
        else if (ModifiedFilesCount > 0)
        {
            stateText = LocalizationService.T($"Изменены другие списки ({ModifiedFilesCount})", $"Other lists modified ({ModifiedFilesCount})");
        }
        else
        {
            stateText = LocalizationService.T("Сохранено", "Saved");
        }

        StatusInfo = LocalizationService.T(
            $"Записей: {lineCount}  •  Размер: {sizeDisplay}  •  {stateText}",
            $"Entries: {lineCount}  •  Size: {sizeDisplay}  •  {stateText}");
    }

    public async Task<(bool Success, int SavedCount, string BannerMessage)> SaveAndApplyAsync()
    {
        if (ActiveItem == null)
        {
            return (false, 0, LocalizationService.T("Список не выбран", "No list selected"));
        }

        var itemsToSave = _listMetadata.Where(IsItemModified).ToList();
        if (itemsToSave.Count == 0)
        {
            itemsToSave.Add(ActiveItem);
        }

        var listsDir = ZapretService.FindListsDirectory();
        int savedCount = 0;

        try
        {
            var writeJobs = new List<(ListMetadataItem Item, bool IsLarge, List<string>? LargeLines, string? CleanLf)>(itemsToSave.Count);
            foreach (var item in itemsToSave)
            {
                if (_largeFileBuffers.TryGetValue(item.FileName, out var largeLines))
                {
                    writeJobs.Add((item, true, largeLines.ToList(), null));
                }
                else if (_isLargeFileOnDisk.GetValueOrDefault(item.FileName, false))
                {
                    // Unloaded large file already on disk — no modifications made.
                    continue;
                }
                else
                {
                    var rawContent = _bufferedContent.GetValueOrDefault(item.FileName, "");
                    var cleanLf = ListFileHelper.NormalizeLineEndingsToLf(rawContent);
                    writeJobs.Add((item, false, null, cleanLf));
                }
            }

            if (writeJobs.Count > 0)
            {
                var savedResults = await Task.Run(() =>
                {
                    Directory.CreateDirectory(listsDir);
                    var results = new List<(ListMetadataItem Item, bool IsLarge, string? CleanLf, long SizeBytes)>(writeJobs.Count);
                    foreach (var job in writeJobs)
                    {
                        var filePath = Path.Combine(listsDir, job.Item.FileName);
                        if (job.IsLarge)
                        {
                            ListFileHelper.WriteLinesNormalized(filePath, job.LargeLines!);
                        }
                        else
                        {
                            ListFileHelper.WriteNormalizedText(filePath, job.CleanLf);
                        }

                        long len = File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
                        results.Add((job.Item, job.IsLarge, job.CleanLf, len));
                    }
                    return results;
                });

                foreach (var res in savedResults)
                {
                    _diskFileSizes[res.Item.FileName] = res.SizeBytes;
                    if (res.IsLarge)
                    {
                        _modifiedLargeFiles.Remove(res.Item.FileName);
                        _isLargeFileOnDisk[res.Item.FileName] = res.SizeBytes > LargeListCharThreshold;
                    }
                    else
                    {
                        _bufferedContent[res.Item.FileName] = res.CleanLf ?? "";
                        _originalContent[res.Item.FileName] = res.CleanLf ?? "";
                    }
                    savedCount++;
                }
            }

            IsModified = IsItemModified(ActiveItem);
            ModifiedFilesCount = CountModifiedFiles();
            UpdateStatusInfo();
        }
        catch (Exception ex)
        {
            string errMsg = LocalizationService.T($"Ошибка сохранения: {ex.Message}", $"Save error: {ex.Message}");
            StatusInfo = errMsg;
            return (false, savedCount, errMsg);
        }

        var applyRes = await Task.Run(() => ZapretService.ApplyListChangesToActiveBypass());
        if (!string.IsNullOrEmpty(applyRes.Error))
        {
            return (false, savedCount, applyRes.Error);
        }

        string msg;
        if (applyRes.LocalRestarted || applyRes.ServiceRestarted)
        {
            msg = savedCount > 1
                ? LocalizationService.T($"Сохранено списков: {savedCount}, правила применены", $"Saved {savedCount} lists and applied rules")
                : LocalizationService.T($"Файл {ActiveItem.FileName} сохранён и применён", $"File {ActiveItem.FileName} saved and applied");
        }
        else if (applyRes.ServiceSynced)
        {
            msg = savedCount > 1
                ? LocalizationService.T($"Сохранено списков: {savedCount}, служба синхронизирована", $"Saved {savedCount} lists and synced service")
                : LocalizationService.T($"Файл {ActiveItem.FileName} сохранён и синхронизирован", $"File {ActiveItem.FileName} saved and synced");
        }
        else
        {
            msg = savedCount > 1
                ? LocalizationService.T($"Сохранено списков: {savedCount}", $"Saved {savedCount} lists")
                : LocalizationService.T($"Файл {ActiveItem.FileName} сохранён", $"File {ActiveItem.FileName} saved");
        }

        return (true, savedCount, msg);
    }

    [RelayCommand]
    private void ResetCurrentFile()
    {
        if (ActiveItem == null) return;

        if (_isLargeFileOnDisk.GetValueOrDefault(ActiveItem.FileName, false) ||
            _largeFileBuffers.ContainsKey(ActiveItem.FileName))
        {
            _modifiedLargeFiles.Remove(ActiveItem.FileName);
            _largeFileBuffers.Remove(ActiveItem.FileName);
            _largeNonEmptyCount.Remove(ActiveItem.FileName);
            LoadActiveItemIntoEditor(ActiveItem);
            return;
        }

        if (_originalContent.TryGetValue(ActiveItem.FileName, out var original))
        {
            _bufferedContent[ActiveItem.FileName] = original;
            LoadActiveItemIntoEditor(ActiveItem);
        }
    }

    [RelayCommand]
    private void ReloadLists()
    {
        ReloadFromDisk();
    }

    [RelayCommand]
    private void OpenActiveFileExternal()
    {
        if (ActiveItem == null) return;
        try
        {
            var filePath = Path.Combine(ZapretService.FindListsDirectory(), ActiveItem.FileName);
            if (File.Exists(filePath))
            {
                Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
            }
        }
        catch { }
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
