using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Navigation;
using ZapretMirrlyGUI.Services;
using ZapretMirrlyGUI.ViewModels;

namespace ZapretMirrlyGUI.Pages;

public class StringToGeometryConverter : Microsoft.UI.Xaml.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is string pathData && !string.IsNullOrWhiteSpace(pathData))
        {
            try
            {
                var xaml = $"<Geometry xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">{pathData}</Geometry>";
                return XamlReader.Load(xaml);
            }
            catch { }
        }
        return null!;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotImplementedException();
}

public sealed partial class ListsPage : Page
{
    public ListsViewModel ViewModel { get; } = new();
    private bool _isFirstLoad = true;
    private bool _isSaving = false;

    public ListsPage()
    {
        InitializeComponent();
        Loaded += ListsPage_Loaded;
        AssetsExtractor.ListsUpdatedExternally += OnListsUpdatedExternally;
    }

    private void OnListsUpdatedExternally()
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (!ViewModel.HasAnyModified)
                ViewModel.ReloadFromDisk();
        });
    }

    public void ReloadListsAfterMigration()
    {
        ViewModel.ReloadFromDisk();
    }

    private void ListsPage_Loaded(object sender, RoutedEventArgs e)
    {
        LocalizationService.ApplyToTree(this);
        ViewModel.RefreshLocalizedMetadata();
        if (_isFirstLoad)
        {
            _isFirstLoad = false;
            AnimationHelper.AnimateElementEntrance(ListsSidebarGrid, -12, 0, 0.985, 200, 0);
            AnimationHelper.AnimateElementEntrance(ListsEditorGrid, 12, 0, 0.985, 200, 30);
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (!ViewModel.HasAnyModified)
            ViewModel.ReloadFromDisk();
    }

    private void SaveChangesButton_Click(object sender, RoutedEventArgs e) => SaveAndFlash();

    private void SaveAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        SaveAndFlash();
        args.Handled = true;
    }

    private async void SaveAndFlash()
    {
        if (_isSaving) return;
        _isSaving = true;
        SaveChangesButton.IsEnabled = false;
        try
        {
            var (success, _, bannerMsg) = await ViewModel.SaveAndApplyAsync();
            AnimationHelper.ShowInlineBannerAsync(
                ListsInlineBanner,
                ListsInlineLabel,
                bannerMsg,
                isError: !success);
            AccessibilityService.Announce(SaveChangesButton, bannerMsg);
        }
        finally
        {
            SaveChangesButton.IsEnabled = true;
            _isSaving = false;
        }
    }

    private void FindNextButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsLargeListMode)
        {
            if (ViewModel.DisplayedLargeRows.Count > 0)
            {
                var first = ViewModel.DisplayedLargeRows[0];
                LargeListView.SelectedItem = first;
                LargeListView.ScrollIntoView(first);
                LargeListView.Focus(FocusState.Programmatic);
            }
            return;
        }

        int startFrom = ListEditorTextBox.SelectionStart + ListEditorTextBox.SelectionLength;
        int idx = ViewModel.FindMatchIndex(startFrom, out int len);
        if (idx >= 0 && len > 0)
        {
            ListEditorTextBox.Focus(FocusState.Programmatic);
            ListEditorTextBox.Select(idx, len);
        }
    }

    private void QuickAddEntryButton_Click(object sender, RoutedEventArgs e) => AddLargeListEntryFromBox();

    private void QuickAddEntryTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            AddLargeListEntryFromBox();
        }
    }

    private void AddLargeListEntryFromBox()
    {
        var addedRow = ViewModel.AddLargeListEntries(QuickAddEntryTextBox.Text);
        if (addedRow == null) return;

        QuickAddEntryTextBox.Text = "";
        LargeListView.SelectedItem = addedRow;
        LargeListView.ScrollIntoView(addedRow);
        AccessibilityService.Announce(
            QuickAddEntryButton,
            LocalizationService.T("Запись добавлена в список", "Entry added to list"));
    }

    private void DeleteLargeListRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is int sourceIndex)
        {
            ViewModel.DeleteLargeListRow(sourceIndex);
        }
    }
}
