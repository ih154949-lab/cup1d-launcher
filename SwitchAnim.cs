using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Cup1d;

/// <summary>
/// The little on / off switches: when you click one, the knob slides across (stretching a bit while it moves),
/// the track fades to pink (on) or grey (off) and the switch gives a small bounce. Then the change happens.
/// A locked switch (owner only) shakes instead.
/// </summary>
public static class SwitchAnim
{
    private static readonly Color OnColor = Color.FromRgb(0xE8, 0x6A, 0xC0), OffColor = Color.FromRgb(0x3A, 0x3A, 0x44);
    private static readonly Duration Slide = new(TimeSpan.FromMilliseconds(190));

    /// <summary>Animate the switch inside this button, then run <paramref name="after"/>.</summary>
    public static void Flip(object sender, Action after)
    {
        if (sender is not Control b || !Find(b, out Border? track, out Ellipse? knob))
        {
            after();
            return;
        }
        bool wasOn = knob!.HorizontalAlignment == HorizontalAlignment.Right;
        double travel = Math.Max(4, track!.ActualWidth - knob.ActualWidth - 6);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        // knob: slide + stretch
        var tg = new TransformGroup();
        var scale = new ScaleTransform(1, 1, knob.ActualWidth / 2, knob.ActualHeight / 2);
        var move = new TranslateTransform();
        tg.Children.Add(scale); tg.Children.Add(move);
        knob.RenderTransform = tg;
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, wasOn ? -travel : travel, Slide) { EasingFunction = ease });
        var stretch = new DoubleAnimationUsingKeyFrames { Duration = Slide };
        stretch.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromPercent(0)));
        stretch.KeyFrames.Add(new LinearDoubleKeyFrame(1.35, KeyTime.FromPercent(0.45)));
        stretch.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1), ease));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, stretch);

        // track: fade colour
        Color from = track.Background is SolidColorBrush sb ? sb.Color : (wasOn ? OnColor : OffColor);
        var brush = new SolidColorBrush(from);
        track.Background = brush;
        brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(wasOn ? OffColor : OnColor, Slide));

        // whole switch: small bounce
        var pop = new ScaleTransform(1, 1, track.ActualWidth / 2, track.ActualHeight / 2);
        track.RenderTransform = pop;
        var bounce = new DoubleAnimationUsingKeyFrames { Duration = new Duration(TimeSpan.FromMilliseconds(260)) };
        bounce.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromPercent(0)));
        bounce.KeyFrames.Add(new EasingDoubleKeyFrame(0.9, KeyTime.FromPercent(0.35), ease));
        bounce.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1), new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 }));
        pop.BeginAnimation(ScaleTransform.ScaleXProperty, bounce);
        pop.BeginAnimation(ScaleTransform.ScaleYProperty, bounce);

        // then actually change it (the list redraws with the new state)
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(230) };
        t.Tick += (_, _) => { t.Stop(); after(); };
        t.Start();
    }

    /// <summary>A switch you can't use (owner only / game open): a quick side-to-side shake.</summary>
    public static void Shake(object sender)
    {
        if (sender is not Control b || !Find(b, out Border? track, out _)) return;
        var move = new TranslateTransform();
        track!.RenderTransform = move;
        var k = new DoubleAnimationUsingKeyFrames { Duration = new Duration(TimeSpan.FromMilliseconds(320)) };
        double[] xs = { 0, -5, 5, -4, 4, -2, 0 };
        for (int i = 0; i < xs.Length; i++) k.KeyFrames.Add(new LinearDoubleKeyFrame(xs[i], KeyTime.FromPercent(i / (double)(xs.Length - 1))));
        move.BeginAnimation(TranslateTransform.XProperty, k);
    }

    // The template is: Button > (Grid >) Border (track) > Ellipse (knob).
    private static bool Find(DependencyObject root, out Border? track, out Ellipse? knob)
    {
        track = null; knob = null;
        Ellipse? e = FindChild<Ellipse>(root);
        if (e == null || VisualTreeHelper.GetParent(e) is not Border b) return false;
        track = b; knob = e;
        return true;
    }

    private static T? FindChild<T>(DependencyObject d) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            DependencyObject c = VisualTreeHelper.GetChild(d, i);
            if (c is T t) return t;
            if (FindChild<T>(c) is T deeper) return deeper;
        }
        return null;
    }
}
