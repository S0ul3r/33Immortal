using System.ComponentModel;
using System.Windows;
using Immortal33.Trainer.ViewModels;

namespace Immortal33.Trainer;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void OnWindowClosing(object sender, CancelEventArgs e)
    {
        (DataContext as MainViewModel)?.OnWindowClosing();
    }
}
