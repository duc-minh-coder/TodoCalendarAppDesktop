using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace TodoCalendarApp;

internal abstract class SmallDialog : Window
{
    protected readonly StackPanel Body = new() { Margin = new Thickness(22, 16, 22, 18) };

    protected SmallDialog(string title, string details)
    {
        Title = title;
        Width = 450;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        SetResourceReference(StyleProperty, "WindowStyle");
        Content = Body;
        var heading = MainWindow.Label(title, "Ink", 21, FontWeights.SemiBold);
        heading.TextWrapping = TextWrapping.Wrap;
        Body.Children.Add(heading);
        var description = MainWindow.Label(details, "Muted", 13);
        description.TextWrapping = TextWrapping.Wrap;
        description.Margin = new Thickness(0, 6, 0, 14);
        Body.Children.Add(description);
    }

    protected static Button Cancel(string text) => new() { Content = text, IsCancel = true, MinWidth = 75 };
}

internal sealed class NoticeWindow : SmallDialog
{
    public NoticeWindow(string title, string details, string? action = null) : base(title, details)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(Cancel(action is null ? "Đóng" : "Hủy"));
        if (action is not null)
        {
            var confirm = new Button { Content = action, Margin = new Thickness(7, 0, 0, 0) };
            confirm.SetResourceReference(StyleProperty, "PrimaryButton");
            confirm.Click += (_, _) => DialogResult = true;
            buttons.Children.Add(confirm);
        }
        Body.Children.Add(buttons);
    }
}

internal sealed class TaskActions : SmallDialog
{
    public bool Single { get; private set; }
    public bool DeleteRequested { get; private set; }

    public static bool HasMultiple(TaskSeries series) => series.RepeatWeekly || series.DaysOfWeek.Count > 1;

    public TaskActions(Occurrence item) : base("Thao tác với task", $"{item.Title}\n{item.Date:dd/MM/yyyy}  •  {item.Hours}")
    {
        RadioButton? single = null;
        if (HasMultiple(item.Series))
        {
            var label = MainWindow.Label("Phạm vi sửa hoặc xóa", "Ink", 13, FontWeights.SemiBold);
            Body.Children.Add(label);
            single = new RadioButton { Content = "Chỉ buổi này", IsChecked = true, GroupName = "Scope", Margin = new Thickness(0, 8, 0, 7) };
            Body.Children.Add(single);
            Body.Children.Add(new RadioButton { Content = "Tất cả các buổi trong chuỗi", GroupName = "Scope", Margin = new Thickness(0, 0, 0, 14) });
        }
        var row = new DockPanel();
        var delete = new Button { Content = "Xóa task" };
        delete.SetResourceReference(ForegroundProperty, "Danger");
        DockPanel.SetDock(delete, Dock.Left);
        row.Children.Add(delete);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(Cancel("Hủy"));
        var edit = new Button { Content = "Sửa task", IsDefault = true, Margin = new Thickness(7, 0, 0, 0) };
        edit.SetResourceReference(StyleProperty, "PrimaryButton");
        buttons.Children.Add(edit);
        row.Children.Add(buttons);
        Body.Children.Add(row);
        edit.Click += (_, _) => Select(false);
        delete.Click += (_, _) => Select(true);

        void Select(bool remove)
        {
            Single = single?.IsChecked == true;
            DeleteRequested = remove;
            DialogResult = true;
        }
    }
}

internal sealed class ReminderWindow : Window
{
    private readonly StackPanel items = new();
    private readonly DispatcherTimer hide = new() { Interval = TimeSpan.FromSeconds(14) };

    public ReminderWindow()
    {
        Title = "Nhắc lịch";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Width = 325;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 330;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SetResourceReference(StyleProperty, "WindowStyle");
        var container = new DockPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var close = new Button { Content = "Đóng", MinHeight = 24, Padding = new Thickness(6, 1, 6, 1) };
        close.SetResourceReference(StyleProperty, "QuietButton");
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(MainWindow.Label("Sắp bắt đầu", "Accent", 15, FontWeights.SemiBold));
        DockPanel.SetDock(header, Dock.Top);
        container.Children.Add(header);
        container.Children.Add(new ScrollViewer { Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var border = new Border { Padding = new Thickness(13), BorderThickness = new Thickness(1), Child = container };
        border.SetResourceReference(Border.BorderBrushProperty, "Accent");
        border.SetResourceReference(Border.BackgroundProperty, "Surface");
        Content = border;
        hide.Tick += (_, _) => Close();
        Closed += (_, _) => hide.Stop();
        SizeChanged += (_, _) => Position();
        Loaded += (_, _) => Position();
    }

    public void Add(IEnumerable<Occurrence> upcoming)
    {
        foreach (var item in upcoming)
        {
            var label = MainWindow.Label($"{CalendarRules.FormatTime(item.Start)}  {item.Title}", "Ink", 13);
            label.Margin = new Thickness(0, 0, 0, 5);
            items.Children.Add(label);
        }
        hide.Stop();
        hide.Start();
    }

    private void Position()
    {
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 16;
        Top = workArea.Bottom - ActualHeight - 16;
    }
}
