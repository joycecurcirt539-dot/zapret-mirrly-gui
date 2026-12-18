using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace ZapretMirrlyGUI.Services;

/// <summary>
/// GPU-accelerated animation primitives for WinUI 3 transitions, status feedback, and micro-interactions.
/// Kept within &lt;= 220ms CubicEase EaseOut without exaggerated bounce or layout-thrashing properties.
/// </summary>
public static class AnimationHelper
{
    private static readonly Dictionary<FrameworkElement, CancellationTokenSource> _bannerTokens = new();

    public static void EnsureRenderTransforms(
        UIElement element,
        out TranslateTransform translateTransform,
        out ScaleTransform scaleTransform)
    {
        if (element.RenderTransformOrigin != new Windows.Foundation.Point(0.5, 0.5))
        {
            element.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        }

        if (element.RenderTransform is TransformGroup group)
        {
            TranslateTransform? foundTranslate = null;
            ScaleTransform? foundScale = null;

            foreach (var t in group.Children)
            {
                if (t is TranslateTransform tt) foundTranslate = tt;
                if (t is ScaleTransform st) foundScale = st;
            }

            if (foundTranslate == null)
            {
                foundTranslate = new TranslateTransform();
                group.Children.Add(foundTranslate);
            }

            if (foundScale == null)
            {
                foundScale = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
                group.Children.Add(foundScale);
            }

            translateTransform = foundTranslate;
            scaleTransform = foundScale;
            return;
        }

        if (element.RenderTransform is TranslateTransform singleTranslate)
        {
            var newGroup = new TransformGroup();
            var newScale = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
            newGroup.Children.Add(singleTranslate);
            newGroup.Children.Add(newScale);
            element.RenderTransform = newGroup;

            translateTransform = singleTranslate;
            scaleTransform = newScale;
            return;
        }

        var newTransformGroup = new TransformGroup();
        translateTransform = new TranslateTransform();
        scaleTransform = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
        newTransformGroup.Children.Add(translateTransform);
        newTransformGroup.Children.Add(scaleTransform);

        element.RenderTransform = newTransformGroup;
    }

    public static void AnimateElementEntrance(
        UIElement element,
        double offsetX, double offsetY,
        double scaleFrom = 0.985,
        int durationMs = 200,
        int delayMs = 0,
        EasingFunctionBase? easing = null)
    {
        if (element == null) return;

        EnsureRenderTransforms(element, out var translate, out var scale);

        if (!AccessibilityService.AreAnimationsEnabled())
        {
            translate.X = 0.0;
            translate.Y = 0.0;
            scale.ScaleX = 1.0;
            scale.ScaleY = 1.0;
            element.Opacity = 1.0;
            return;
        }

        translate.X = offsetX;
        translate.Y = offsetY;
        scale.ScaleX = scaleFrom;
        scale.ScaleY = scaleFrom;
        element.Opacity = 0.0;

        var sb = new Storyboard();
        if (delayMs > 0)
        {
            sb.BeginTime = TimeSpan.FromMilliseconds(delayMs);
        }

        var curve = easing ?? new CubicEase { EasingMode = EasingMode.EaseOut };

        if (Math.Abs(offsetX) > 0.01)
        {
            var animX = new DoubleAnimation
            {
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = curve
            };
            Storyboard.SetTarget(animX, translate);
            Storyboard.SetTargetProperty(animX, "X");
            sb.Children.Add(animX);
        }

        if (Math.Abs(offsetY) > 0.01)
        {
            var animY = new DoubleAnimation
            {
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = curve
            };
            Storyboard.SetTarget(animY, translate);
            Storyboard.SetTargetProperty(animY, "Y");
            sb.Children.Add(animY);
        }

        if (Math.Abs(scaleFrom - 1.0) > 0.001)
        {
            var animScaleX = new DoubleAnimation
            {
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = curve
            };
            Storyboard.SetTarget(animScaleX, scale);
            Storyboard.SetTargetProperty(animScaleX, "ScaleX");
            sb.Children.Add(animScaleX);

            var animScaleY = new DoubleAnimation
            {
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = curve
            };
            Storyboard.SetTarget(animScaleY, scale);
            Storyboard.SetTargetProperty(animScaleY, "ScaleY");
            sb.Children.Add(animScaleY);
        }

        var animFade = new DoubleAnimation
        {
            To = 1.0,
            Duration = TimeSpan.FromMilliseconds(durationMs),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(animFade, element);
        Storyboard.SetTargetProperty(animFade, "Opacity");
        sb.Children.Add(animFade);

        sb.Begin();
    }

    public static void AnimatePanelSwitch(UIElement panel, int durationMs = 160)
    {
        AnimateElementEntrance(panel, 0, 8, scaleFrom: 0.99, durationMs: durationMs, delayMs: 0);
    }

    public static Storyboard CreateStatusPulseStoryboard(UIElement target)
    {
        var sb = new Storyboard
        {
            RepeatBehavior = RepeatBehavior.Forever,
            AutoReverse = true
        };

        var opacityAnim = new DoubleAnimation
        {
            From = 1.0,
            To = AccessibilityService.AreAnimationsEnabled() ? 0.55 : 1.0,
            Duration = TimeSpan.FromMilliseconds(1300),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        Storyboard.SetTarget(opacityAnim, target);
        Storyboard.SetTargetProperty(opacityAnim, "Opacity");
        sb.Children.Add(opacityAnim);
        return sb;
    }

    public static async void FlashCopyConfirmationAsync(FontIcon icon, string originalGlyph = "\uE8C8")
    {
        if (icon == null) return;

        var localForeground = icon.ReadLocalValue(IconElement.ForegroundProperty);
        icon.Glyph = "\uE73E";
        if (Application.Current.Resources.TryGetValue("StatusSuccessBrush", out var successObj) && successObj is Brush successBrush)
        {
            icon.Foreground = successBrush;
        }
        else if (Application.Current.Resources.ThemeDictionaries.TryGetValue(
                     icon.ActualTheme == ElementTheme.Light ? "Light" : "Dark", out var dictObj) &&
                 dictObj is ResourceDictionary themeDict &&
                 themeDict.TryGetValue("StatusSuccessBrush", out var themedBrush) &&
                 themedBrush is Brush tb)
        {
            icon.Foreground = tb;
        }

        AnimateElementEntrance(icon, 0, 0, scaleFrom: 0.9, durationMs: 140);

        await Task.Delay(1400);
        try
        {
            icon.Glyph = originalGlyph;
            if (localForeground == DependencyProperty.UnsetValue)
            {
                icon.ClearValue(IconElement.ForegroundProperty);
            }
            else if (localForeground is Brush b)
            {
                icon.Foreground = b;
            }
        }
        catch { }
    }

    public static async void ShowInlineBannerAsync(Border banner, TextBlock label, string message, bool isError = false, int durationMs = 2600)
    {
        if (banner == null || label == null) return;

        if (_bannerTokens.TryGetValue(banner, out var oldCts))
        {
            oldCts.Cancel();
            oldCts.Dispose();
        }
        var cts = new CancellationTokenSource();
        _bannerTokens[banner] = cts;

        label.Text = message;

        var themeKey = banner.ActualTheme == ElementTheme.Light ? "Light" : "Dark";
        if (Application.Current.Resources.ThemeDictionaries.TryGetValue(themeKey, out var dictObj) &&
            dictObj is ResourceDictionary dict)
        {
            string fgKey = isError ? "StatusDangerBrush" : "StatusSuccessBrush";
            string bgKey = isError ? "StatusDangerBgBrush" : "StatusSuccessBgBrush";
            string brKey = isError ? "StatusDangerBorderBrush" : "StatusSuccessBorderBrush";

            if (dict.TryGetValue(fgKey, out var fgObj) && fgObj is Brush fg) label.Foreground = fg;
            if (dict.TryGetValue(bgKey, out var bgObj) && bgObj is Brush bg) banner.Background = bg;
            if (dict.TryGetValue(brKey, out var brObj) && brObj is Brush br) banner.BorderBrush = br;
        }

        banner.Visibility = Visibility.Visible;
        AnimateElementEntrance(banner, 0, -4, scaleFrom: 0.98, durationMs: 160);
        AccessibilityService.Announce(label, message);

        try
        {
            await Task.Delay(durationMs, cts.Token);
            if (!cts.IsCancellationRequested)
            {
                await AnimateElementExitAsync(banner, 0, -4, scaleTo: 0.98, durationMs: 130);
                if (!cts.IsCancellationRequested)
                {
                    banner.Visibility = Visibility.Collapsed;
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    public static async Task AnimateElementExitAsync(
        UIElement element,
        double targetOffsetX, double targetOffsetY,
        double scaleTo = 0.97,
        int durationMs = 130)
    {
        EnsureRenderTransforms(element, out var translate, out var scale);

        if (!AccessibilityService.AreAnimationsEnabled())
        {
            translate.X = targetOffsetX;
            translate.Y = targetOffsetY;
            scale.ScaleX = scaleTo;
            scale.ScaleY = scaleTo;
            element.Opacity = 0.0;
            return;
        }

        var tcs = new TaskCompletionSource<bool>();
        var sb = new Storyboard();
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };

        if (Math.Abs(targetOffsetX) > 0.01)
        {
            var animX = new DoubleAnimation
            {
                To = targetOffsetX,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = easing
            };
            Storyboard.SetTarget(animX, translate);
            Storyboard.SetTargetProperty(animX, "X");
            sb.Children.Add(animX);
        }

        if (Math.Abs(targetOffsetY) > 0.01)
        {
            var animY = new DoubleAnimation
            {
                To = targetOffsetY,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = easing
            };
            Storyboard.SetTarget(animY, translate);
            Storyboard.SetTargetProperty(animY, "Y");
            sb.Children.Add(animY);
        }

        if (Math.Abs(scaleTo - 1.0) > 0.001)
        {
            var animScaleX = new DoubleAnimation
            {
                To = scaleTo,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = easing
            };
            Storyboard.SetTarget(animScaleX, scale);
            Storyboard.SetTargetProperty(animScaleX, "ScaleX");
            sb.Children.Add(animScaleX);

            var animScaleY = new DoubleAnimation
            {
                To = scaleTo,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = easing
            };
            Storyboard.SetTarget(animScaleY, scale);
            Storyboard.SetTargetProperty(animScaleY, "ScaleY");
            sb.Children.Add(animScaleY);
        }

        var animFade = new DoubleAnimation
        {
            To = 0.0,
            Duration = TimeSpan.FromMilliseconds(durationMs),
            EasingFunction = easing
        };
        Storyboard.SetTarget(animFade, element);
        Storyboard.SetTargetProperty(animFade, "Opacity");
        sb.Children.Add(animFade);

        sb.Completed += (s, e) => tcs.TrySetResult(true);
        sb.Begin();

        await tcs.Task;
    }

    public static void AnimateOrbLiquidPulse(UIElement element, int durationMs = 200, int delayMs = 0)
    {
        AnimateElementEntrance(element, 0, 0, scaleFrom: 0.92, durationMs: Math.Min(220, durationMs), delayMs: delayMs);
    }

    public static async Task AnimatePageExitAsync(Page page)
    {
        if (page == null) return;
        await AnimateElementExitAsync(page, 0, 8, scaleTo: 0.985, durationMs: 120);
    }
}
