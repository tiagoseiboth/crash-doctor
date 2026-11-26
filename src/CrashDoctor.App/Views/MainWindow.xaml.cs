using System.Windows;
using CrashDoctor.App.ViewModels;

namespace CrashDoctor.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is MainViewModel vm)
                await vm.PsuStress.RefreshSensorsCommand.ExecuteAsync(null);
        };
    }
}
