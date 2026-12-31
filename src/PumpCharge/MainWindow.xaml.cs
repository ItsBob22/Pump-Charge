using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using PumpCharge.Controls;

namespace PumpCharge;

public partial class MainWindow : Window
{
    private const string DecorText = """
        #INCLUDE { plugins, patchers } FROM "BepInEx";
        for (mod* m = active->mods; m; m = m->next) {
            if (m->enabled) inject(machine, m);
        }
        """;

    private const double MinHeightForDecor = 770;

    private bool _dragging;

    public MainWindow()
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        SourceInitialized += (_, _) => RoundWindowCorners();
        Motion.SetTypedText(Decor, DecorText);
        Activated += async (_, _) => await ViewModel.OnActivatedAsync();
        SizeChanged += (_, _) =>
            Decor.Visibility = ActualHeight < MinHeightForDecor ? Visibility.Collapsed : Visibility.Visible;
        StateChanged += (_, _) => OnWindowStateChanged();
        Closing += (_, _) => SaveFocusedTextBox();
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    private void RoundWindowCorners()
    {
        const int cornerPreference = 33;
        var round = 2;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, cornerPreference, ref round, sizeof(int));
    }

    private static void SaveFocusedTextBox()
    {
        if (Keyboard.FocusedElement is TextBox box) box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void OnMaximize(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void OnClose(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void OnWindowStateChanged()
    {
        var maximized = WindowState == WindowState.Maximized;
        var border = SystemParameters.WindowResizeBorderThickness;
        const double paddedBorder = 4;
        Root.Margin = maximized
            ? new Thickness(
                border.Left + paddedBorder,
                border.Top + paddedBorder,
                border.Right + paddedBorder,
                border.Bottom + paddedBorder)
            : new Thickness();
        var name = maximized ? "Restore" : "Maximize";
        MaximizeButton.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(MaximizeButton, name);
        MaximizeButton.Content = maximized ? "M1,3 H7 V9 H1 Z M3,3 V1 H9 V7 H7" : "M1,1 H9 V9 H1 Z";
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        var hasFiles = e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = hasFiles ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        ShowDropOverlay(hasFiles);
    }

    protected override void OnDragLeave(DragEventArgs e) => ShowDropOverlay(false);

    protected override async void OnDrop(DragEventArgs e)
    {
        ShowDropOverlay(false);
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) await ViewModel.ImportAsync(paths);
    }

    private void ShowDropOverlay(bool show)
    {
        if (_dragging == show) return;
        _dragging = show;
        Motion.Fade(DropOverlay, show);
    }
}
