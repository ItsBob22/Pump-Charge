using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;

namespace PumpCharge.Pages;

public partial class ConfigPage : UserControl
{
    public ConfigPage()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is ConfigViewModel old) old.PropertyChanged -= OnViewModelChanged;
            if (e.NewValue is ConfigViewModel now) now.PropertyChanged += OnViewModelChanged;
        };
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConfigViewModel.Sections)) Settings.ScrollToTop();
    }

    private void OnTextKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
}
