using System;
using System.Diagnostics;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using ZapretMirrlyGUI.Services;

namespace ZapretMirrlyGUI.Pages;

public sealed partial class SupportPage : Page
{
    private const string PrimaryCloudTipsUrl = "https://pay.cloudtips.ru/p/e8c24aee";
    private bool _isFirstLoad = true;

    public SupportPage()
    {
        InitializeComponent();

        var assetsPath = AssetsExtractor.GetAssetsPath();
        var qrPath = Path.Combine(assetsPath, "cloudtips-qr-code.png");
        if (!File.Exists(qrPath))
            qrPath = Path.Combine(AppContext.BaseDirectory, "Assets", "cloudtips-qr-code.png");
        if (File.Exists(qrPath))
            QrCodeImage.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(qrPath));
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LocalizationService.ApplyToTree(this);
        if (_isFirstLoad)
        {
            _isFirstLoad = false;
            AnimationHelper.AnimateElementEntrance(SupportHeaderPanel, 0, -10, 0.99, 180, 0);
            AnimationHelper.AnimateElementEntrance(SupportQrHeroCard, -12, 0, 0.985, 200, 20);
            AnimationHelper.AnimateElementEntrance(SupportRightColumn, 12, 0, 0.985, 200, 40);
        }
    }

    private void DonateButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { }
        }
    }

    private void CopyDonateLinkButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dp = new DataPackage();
            dp.SetText(PrimaryCloudTipsUrl);
            Clipboard.SetContent(dp);
            AnimationHelper.FlashCopyConfirmationAsync(CopyDonateIcon, "\uE8C8");
            AccessibilityService.Announce(CopyDonateLinkButton, LocalizationService.T("Ссылка CloudTips скопирована.", "CloudTips link copied."));
        }
        catch { }
    }
}
