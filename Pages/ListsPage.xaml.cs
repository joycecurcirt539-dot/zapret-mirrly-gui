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

    public ListsPage()
    {
        InitializeComponent();
        Loaded += ListsPage_Loaded;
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
        if (!ViewModel.IsModified)
            ViewModel.ReloadFromDisk();
    }

    private void SaveChangesButton_Click(object sender, RoutedEventArgs e) => SaveAndFlash();

    private void SaveAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        SaveAndFlash();
        args.Handled = true;
    }

    private void SaveAndFlash()
    {
        ViewModel.SaveCurrentFileCommand.Execute(null);
        string bannerMsg = LocalizationService.T($"Файл {ViewModel.ActiveFileName} сохранён", $"File {ViewModel.ActiveFileName} saved");
        AnimationHelper.ShowInlineBannerAsync(
            ListsInlineBanner,
            ListsInlineLabel,
            bannerMsg,
            isError: false);
        AccessibilityService.Announce(SaveChangesButton, bannerMsg);
    }

    private void FindNextButton_Click(object sender, RoutedEventArgs e)
    {
        int idx = ViewModel.FindFirstMatchIndex(out int len);
        if (idx >= 0 && len > 0)
        {
            ListEditorTextBox.Focus(FocusState.Programmatic);
            ListEditorTextBox.Select(idx, len);
        }
    }
}
