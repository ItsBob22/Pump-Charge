using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace PumpCharge.Controls;

public sealed class ConfirmButton : Button
{
    private const string ConfirmText = "CONFIRM";
    private static readonly TimeSpan AccidentalDoubleClick = TimeSpan.FromMilliseconds(400);

    private static readonly DependencyPropertyKey IsArmedKey = DependencyProperty.RegisterReadOnly(
        nameof(IsArmed), typeof(bool), typeof(ConfirmButton), new PropertyMetadata(false));
    public static readonly DependencyProperty IsArmedProperty = IsArmedKey.DependencyProperty;

    private readonly DispatcherTimer _timeout = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly Stopwatch _sinceArmed = new();
    private object? _originalContent;

    public ConfirmButton()
    {
        _timeout.Tick += (_, _) => Disarm();
        Unloaded += (_, _) => Disarm();
    }

    public bool IsArmed => (bool)GetValue(IsArmedProperty);

    protected override void OnClick()
    {
        if (!IsArmed)
        {
            Arm();
            return;
        }
        if (_sinceArmed.Elapsed < AccidentalDoubleClick) return;
        Disarm();
        base.OnClick();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Disarm();
    }

    private void Arm()
    {
        _originalContent = Content;
        SetCurrentValue(ContentProperty, ConfirmText);
        SetValue(IsArmedKey, true);
        _sinceArmed.Restart();
        _timeout.Start();
    }

    private void Disarm()
    {
        _timeout.Stop();
        if (!IsArmed) return;
        SetValue(IsArmedKey, false);
        SetCurrentValue(ContentProperty, _originalContent);
    }
}
