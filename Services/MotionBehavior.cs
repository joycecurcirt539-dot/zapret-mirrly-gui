using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace ZapretMirrlyGUI.Services;

/// <summary>
/// Attached GPU tactile press scale behavior (emil-design-eng: 0.975 on press, 110ms/150ms CubicEase EaseOut).
/// </summary>
public static class MotionBehavior
{
    public static readonly DependencyProperty PressScaleProperty =
        DependencyProperty.RegisterAttached(
            "PressScale",
            typeof(bool),
            typeof(MotionBehavior),
            new PropertyMetadata(false, OnPressScaleChanged));

    private static readonly Dictionary<UIElement, Storyboard> _activeStoryboards = new();

    public static bool GetPressScale(DependencyObject obj) => (bool)obj.GetValue(PressScaleProperty);
    public static void SetPressScale(DependencyObject obj, bool value) => obj.SetValue(PressScaleProperty, value);

    private static void OnPressScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element) return;

        bool enable = e.NewValue is true;
        if (enable)
        {
            element.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPointerPressed), true);
            element.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(OnPointerReleased), true);
            element.AddHandler(UIElement.PointerExitedEvent, new PointerEventHandler(OnPointerReleased), true);
            element.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(OnPointerReleased), true);
        }
        else
        {
            element.RemoveHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPointerPressed));
            element.RemoveHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(OnPointerReleased));
            element.RemoveHandler(UIElement.PointerExitedEvent, new PointerEventHandler(OnPointerReleased));
            element.RemoveHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(OnPointerReleased));
        }
    }

    private static void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (sender is UIElement element)
            AnimateScale(element, 0.975, 110);
    }

    private static void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (sender is UIElement element)
            AnimateScale(element, 1.0, 150);
    }

    private static void AnimateScale(UIElement element, double targetScale, int durationMs)
    {
        AnimationHelper.EnsureRenderTransforms(element, out _, out var scale);

        if (!AccessibilityService.AreAnimationsEnabled())
        {
            scale.ScaleX = 1.0;
            scale.ScaleY = 1.0;
            return;
        }

        if (_activeStoryboards.TryGetValue(element, out var oldSb))
        {
            oldSb.Stop();
            _activeStoryboards.Remove(element);
        }

        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        var sb = new Storyboard();

        var animX = new DoubleAnimation
        {
            To = targetScale,
            Duration = TimeSpan.FromMilliseconds(durationMs),
            EasingFunction = easing
        };
        Storyboard.SetTarget(animX, scale);
        Storyboard.SetTargetProperty(animX, "ScaleX");
        sb.Children.Add(animX);

        var animY = new DoubleAnimation
        {
            To = targetScale,
            Duration = TimeSpan.FromMilliseconds(durationMs),
            EasingFunction = easing
        };
        Storyboard.SetTarget(animY, scale);
        Storyboard.SetTargetProperty(animY, "ScaleY");
        sb.Children.Add(animY);

        sb.Completed += (s, _) =>
        {
            if (_activeStoryboards.TryGetValue(element, out var cur) && ReferenceEquals(cur, sb))
                _activeStoryboards.Remove(element);
        };

        _activeStoryboards[element] = sb;
        sb.Begin();
    }
}
