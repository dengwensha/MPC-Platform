using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MPC.Desktop.ViewModels;

namespace MPC.Desktop.SmokeTests;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        try
        {
            VerifyViewModelNotifications();
            VerifyWindowBinding();
            Console.WriteLine("PASS: 2/2 MVVM checks (notifications and live WPF binding).");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void VerifyViewModelNotifications()
    {
        var viewModel = new MainWindowViewModel();
        Require(viewModel.StatusText == "No model loaded", "Initial status is incorrect.");
        var notifications = 0;
        viewModel.PropertyChanged += (sender, args) =>
        {
            Require(ReferenceEquals(sender, viewModel), "Unexpected event sender.");
            Require(args.PropertyName == nameof(MainWindowViewModel.StatusText), "Unexpected property notification.");
            Require(viewModel.StatusText == "Test status", "Notification occurred before state update.");
            notifications++;
        };

        viewModel.StatusText = "Test status";
        viewModel.StatusText = "Test status";
        Require(notifications == 1, "Expected exactly one notification for a changed value.");
        Console.WriteLine("PASS: initial status, correct change notification and duplicate suppression.");
    }

    private static void VerifyWindowBinding()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new MainWindow();
        try
        {
            window.Show();
            DrainDispatcher(window.Dispatcher);

            Require(window.Title == "MPC", "Shell title changed.");
            var viewModel = window.DataContext as MainWindowViewModel
                ?? throw new InvalidOperationException("Expected MainWindowViewModel as DataContext.");
            var status = window.FindName("StatusTextBlock") as TextBlock
                ?? throw new InvalidOperationException("Status element not found.");
            Require(status.GetBindingExpression(TextBlock.TextProperty) is not null, "Missing status binding.");
            Require(status.Text == "No model loaded", "Initial status was not rendered by the binding.");

            viewModel.StatusText = "Binding verification";
            DrainDispatcher(window.Dispatcher);
            Require(status.Text == "Binding verification", "View did not follow a notified status change.");
            Console.WriteLine("PASS: real window DataContext and live status binding.");
        }
        finally
        {
            window.Close();
            app.Shutdown();
        }
    }

    private static void DrainDispatcher(Dispatcher dispatcher)
    {
        dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
