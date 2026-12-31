using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PumpCharge.Controls;

public static class Motion
{
    private const double SlideDistance = 16;
    private const double MillisecondsPerCharacter = 12;
    private const double MaxTypingMilliseconds = 600;
    private static readonly Duration RevealDuration = TimeSpan.FromMilliseconds(220);
    private static readonly Duration FadeDuration = TimeSpan.FromMilliseconds(120);

    private static bool Enabled => SystemParameters.ClientAreaAnimation;

    public static readonly DependencyProperty RevealProperty = DependencyProperty.RegisterAttached(
        "Reveal", typeof(int), typeof(Motion), new PropertyMetadata(-1, OnRevealChanged));

    public static int GetReveal(DependencyObject o) => (int)o.GetValue(RevealProperty);
    public static void SetReveal(DependencyObject o, int value) => o.SetValue(RevealProperty, value);

    private static void OnRevealChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not FrameworkElement element || !Enabled) return;
        element.Opacity = 0;
        element.Loaded += (_, _) =>
        {
            var delay = TimeSpan.FromMilliseconds(GetReveal(element));
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var slide = new TranslateTransform(-SlideDistance, 0);
            element.RenderTransform = slide;
            element.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, RevealDuration) { BeginTime = delay, EasingFunction = ease });
            slide.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-SlideDistance, 0, RevealDuration) { BeginTime = delay, EasingFunction = ease });
        };
    }

    public static readonly DependencyProperty TypedTextProperty = DependencyProperty.RegisterAttached(
        "TypedText", typeof(string), typeof(Motion), new PropertyMetadata("", OnTypedTextChanged));

    public static string GetTypedText(DependencyObject o) => (string)o.GetValue(TypedTextProperty);
    public static void SetTypedText(DependencyObject o, string value) => o.SetValue(TypedTextProperty, value);

    public static readonly DependencyProperty TypeDelayProperty = DependencyProperty.RegisterAttached(
        "TypeDelay", typeof(int), typeof(Motion), new PropertyMetadata(0));

    public static int GetTypeDelay(DependencyObject o) => (int)o.GetValue(TypeDelayProperty);
    public static void SetTypeDelay(DependencyObject o, int value) => o.SetValue(TypeDelayProperty, value);

    private static readonly DependencyProperty TypedCountProperty = DependencyProperty.RegisterAttached(
        "TypedCount", typeof(int), typeof(Motion),
        new PropertyMetadata(0, (o, e) => ShowTyped((TextBlock)o, (int)e.NewValue)));

    private static void OnTypedTextChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not TextBlock block) return;
        var length = (e.NewValue as string)?.Length ?? 0;
        block.BeginAnimation(TypedCountProperty, null);
        if (!Enabled || length == 0)
        {
            block.SetValue(TypedCountProperty, length);
            ShowTyped(block, length);
            return;
        }

        block.SetValue(TypedCountProperty, 0);
        ShowTyped(block, 0);
        var duration = TimeSpan.FromMilliseconds(Math.Min(length * MillisecondsPerCharacter, MaxTypingMilliseconds));
        var delay = block.IsLoaded ? TimeSpan.Zero : TimeSpan.FromMilliseconds(GetTypeDelay(block));
        var typing = new Int32Animation(0, length, duration) { BeginTime = delay };
        if (block.IsLoaded) block.BeginAnimation(TypedCountProperty, typing);
        else block.Loaded += Start;

        void Start(object sender, RoutedEventArgs args)
        {
            block.Loaded -= Start;
            if (Equals(GetTypedText(block), e.NewValue)) block.BeginAnimation(TypedCountProperty, typing);
        }
    }

    private static void ShowTyped(TextBlock block, int count)
    {
        var text = GetTypedText(block) ?? "";
        count = Math.Clamp(count, 0, text.Length);
        block.Inlines.Clear();
        block.Inlines.Add(new Run(text[..count]));
        if (count < text.Length) block.Inlines.Add(new Run(text[count..]) { Foreground = Brushes.Transparent });
    }

    public static void Fade(UIElement element, bool show)
    {
        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(show ? 1 : 0, Enabled ? FadeDuration : TimeSpan.Zero));
    }
}
