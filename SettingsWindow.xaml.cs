using System.Windows;

namespace TodoCalendarApp;

public partial class SettingsWindow : Window
{
    private readonly MainWindow main;

    public SettingsWindow(MainWindow main)
    {
        this.main = main;
        InitializeComponent();
        Owner = main;
        Reminders.IsChecked = main.RemindersEnabled;
    }

    private void ToggleReminders(object sender, RoutedEventArgs e)
    {
        if (!main.ChangeReminders(Reminders.IsChecked == true, this)) Reminders.IsChecked = main.RemindersEnabled;
    }

    private void Export(object sender, RoutedEventArgs e) => main.Export(this);

    private void Import(object sender, RoutedEventArgs e)
    {
        if (main.Import(this)) Reminders.IsChecked = main.RemindersEnabled;
    }
}
