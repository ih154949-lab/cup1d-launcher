using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Cup1d;

/// <summary>
/// Launcher animations:
///  - UiAnim.Press (on every button style): grows a little when you hover, squishes when you press, springs back.
///  - UiAnim.Lift (on cards): floats up a bit and brightens when you hover.
///  - PageIn: a page fades and slides in when you switch tabs; Stagger: list items pop in one after another.
///  - WindowIn: the window fades and zooms in when it opens.
/// </summary>
public static class UiAnim
{
    private static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 };

    // ---------- buttons ----------
    public static readonly DependencyProperty PressProperty =
        DependencyProperty.RegisterAttached("Press", typeof(bool), typeof(UiAnim), new PropertyMetadata(false, OnPress));
    public static void SetPress(DependencyObject d, bool v) => d.SetValue(PressProperty, v);
    public static bool GetPress(DependencyObject d) => (bool)d.GetValue(PressProperty);

    private static void OnPress(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement f || e.NewValue is not true) return;
        f.RenderTransformOrigin = new Point(0.5, 0.5);
        f.MouseEnter += (_, _) => Scale(f, 1.04, 140, Out);
        f.MouseLeave += (_, _) => Scale(f, 1.0, 160, Out);
        f.PreviewMouseLeftButtonDown += (_, _) => Scale(f, 0.94, 80, Out);
        f.PreviewMouseLeftButtonUp += (_, _) => Scale(f, f.IsMouseOver ? 1.04 : 1.0, 260, Spring);
    }

    private static void Scale(FrameworkElement f, double to, int ms, IEasingFunction ease)
    {
        if (f.RenderTransform is not ScaleTransform s || s.IsFrozen) { s = new ScaleTransform(1, 1); f.RenderTransform = s; }
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    // ---------- cards ----------
    public static readonly DependencyProperty LiftProperty =
        DependencyProperty.RegisterAttached("Lift", typeof(bool), typeof(UiAnim), new PropertyMetadata(false, OnLift));
    public static void SetLift(DependencyObject d, bool v) => d.SetValue(LiftProperty, v);
    public static bool GetLift(DependencyObject d) => (bool)d.GetValue(LiftProperty);

    private static void OnLift(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement f || e.NewValue is not true) return;
        var t = new TranslateTransform();
        f.RenderTransform = t;
        f.MouseEnter += (_, _) =>
        {
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-3, TimeSpan.FromMilliseconds(160)) { EasingFunction = Out });
            f.Effect ??= new System.Windows.Media.Effects.DropShadowEffect { Color = Color.FromRgb(0xE8, 0x6A, 0xC0), BlurRadius = 0, ShadowDepth = 0, Opacity = 0.35 };
            ((System.Windows.Media.Effects.DropShadowEffect)f.Effect).BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty,
                new DoubleAnimation(18, TimeSpan.FromMilliseconds(200)));
        };
        f.MouseLeave += (_, _) =>
        {
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = Out });
            if (f.Effect is System.Windows.Media.Effects.DropShadowEffect sh)
                sh.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)));
        };
        // pop in when it first shows up (lists fill one after another)
        f.Loaded += (_, _) => Appear(f);
    }

    private static int appearCount;
    private static DateTime appearBatch = DateTime.MinValue;

    private static void Appear(FrameworkElement f)
    {
        if ((DateTime.UtcNow - appearBatch).TotalMilliseconds > 250) { appearCount = 0; }
        appearBatch = DateTime.UtcNow;
        int n = Math.Min(appearCount++, 12);
        var begin = TimeSpan.FromMilliseconds(30 * n);
        f.Opacity = 0;
        f.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { BeginTime = begin });
        if (f.RenderTransform is TranslateTransform t)
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(260)) { BeginTime = begin, EasingFunction = Out });
    }

    // ---------- pages / window ----------
    public static void PageIn(FrameworkElement page)
    {
        if (page.Visibility != Visibility.Visible) return;
        var t = page.RenderTransform as TranslateTransform;
        if (t == null || t.IsFrozen) { t = new TranslateTransform(); page.RenderTransform = t; }
        page.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = Out });
    }

    public static void WindowIn(Window w)
    {
        if (w.Content is not FrameworkElement root) return;
        root.RenderTransformOrigin = new Point(0.5, 0.5);
        var s = new ScaleTransform(0.97, 0.97);
        root.RenderTransform = s;
        root.Opacity = 0;
        root.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
        var a = new DoubleAnimation(0.97, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = Out };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }
}
