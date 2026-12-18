using System.Windows;
using MPC.Desktop.ViewModels;

namespace MPC.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainWindowViewModel();
    }
}
