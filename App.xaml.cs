using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace TodoCalendarApp;

public partial class App : Application
{
    private Mutex? instance;
    private bool ownsInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("vi-VN");
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("vi-VN")));

        instance = new Mutex(true, @"Local\TodoCalendarApp", out ownsInstance);
        if (!ownsInstance)
        {
            MessageBox.Show("Ứng dụng lịch cá nhân đang mở.", "Lịch cá nhân", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        CalendarData data;
        try
        {
            if (File.Exists(CalendarStore.DataPath)) data = CalendarStore.Read(CalendarStore.DataPath);
            else
            {
                data = CalendarStore.Samples(CalendarRules.Today);
                CalendarStore.Write(data, CalendarStore.DataPath);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            MessageBox.Show($"Không thể mở dữ liệu lịch tại:\n{CalendarStore.DataPath}\n\n{exception.Message}",
                "Lịch cá nhân", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        ApplyTheme(data.DarkMode);
        MainWindow = new MainWindow(data);
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (ownsInstance) instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }

    public static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public static void ApplyTheme(bool dark)
    {
        (string Key, string Dark, string Light)[] colors =
        [
            ("Shell", "#10141D", "#F5F7FC"), ("Surface", "#151A25", "#FFFFFF"),
            ("Raised", "#1C2331", "#EFF2FA"), ("Hover", "#283249", "#E1E8F8"),
            ("Line", "#283141", "#DFE5EF"), ("HalfLine", "#202837", "#EBEFF6"),
            ("Ink", "#F1F4FC", "#1C263B"), ("Muted", "#A3AFC4", "#53617A"),
            ("Accent", "#A5B4FC", "#4A50C6"), ("Primary", "#B8C3FF", "#4E55CD"),
            ("PrimaryText", "#141934", "#FFFFFF"), ("TodaySurface", "#191F30", "#F2F4FF"),
            ("Danger", "#FDA4AF", "#AD2344"), ("Now", "#FB7185", "#D43855")
        ];
        foreach (var color in colors) Current.Resources[color.Key] = Brush(dark ? color.Dark : color.Light);
    }
}
