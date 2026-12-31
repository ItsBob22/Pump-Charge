using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PumpCharge.Pages;

public partial class ProfilesPage : UserControl
{
    public ProfilesPage() => InitializeComponent();

    private void OnRenameBoxShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;
        var box = (TextBox)sender;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            box.Focus();
            box.SelectAll();
        });
    }
}
