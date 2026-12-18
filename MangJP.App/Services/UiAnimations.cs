using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MangJP.App.Services;

public static class UiAnimations
{
    private static readonly CubicEase EaseOut = new() { EasingMode = EasingMode.EaseOut };

    public static void AnimateViewEntrance(UIElement element)
    {
        var translate = new TranslateTransform(0, 14);
        element.RenderTransform = translate;
        element.Opacity = 0;

        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = EaseOut };
        var slide = new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = EaseOut };
        slide.Completed += (_, _) => element.RenderTransform = Transform.Identity;

        element.BeginAnimation(UIElement.OpacityProperty, fade);
        translate.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    public static void AnimateToastIn(UIElement element)
    {
        var translate = new TranslateTransform(0, 18);
        element.RenderTransform = translate;
        element.Opacity = 0;

        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = EaseOut };
        var slide = new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = EaseOut };

        element.BeginAnimation(UIElement.OpacityProperty, fade);
        translate.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    public static void AnimateWidth(FrameworkElement element, double toWidth)
    {
        double from = element.ActualWidth > 0
            ? element.ActualWidth
            : (double.IsNaN(element.Width) ? 0 : element.Width);
        var anim = new DoubleAnimation(from, Math.Max(0, toWidth), TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = EaseOut
        };
        element.BeginAnimation(FrameworkElement.WidthProperty, anim);
    }

    public static void AnimateFlip(FrameworkElement card, Action onMidpoint)
    {
        card.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
        var scale = new ScaleTransform(1, 1);
        card.RenderTransform = scale;

        var shrink = new DoubleAnimation(1, 0.02, TimeSpan.FromMilliseconds(110))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        shrink.Completed += (_, _) =>
        {
            onMidpoint();
            var expand = new DoubleAnimation(0.02, 1, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = EaseOut
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, expand);
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
    }

    public static void AnimateShake(UIElement element)
    {
        var translate = new TranslateTransform(0, 0);
        element.RenderTransform = translate;

        var kf = new DoubleAnimationUsingKeyFrames();
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(-7, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(45))));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(7, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(95))));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(-5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(145))));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(195))));
        kf.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(245))));

        translate.BeginAnimation(TranslateTransform.XProperty, kf);
    }

    public static void AnimatePop(UIElement element)
    {
        element.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
        var scale = new ScaleTransform(0.92, 0.92);
        element.RenderTransform = scale;

        var anim = new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }
}
