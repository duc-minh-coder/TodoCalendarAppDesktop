using Microsoft.Win32;
using System.Globalization;
using System.IO;
using System.Media;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TodoCalendarApp;

public partial class MainWindow : Window
{
    private const double MinuteHeight = 1.2;
    private const double GutterWidth = 61;
    private const double SidebarWidth = 270;
    private const int FirstHour = 6;
    private static readonly DateOnly MinDate = new(1, 1, 8);
    private static readonly DateOnly MaxDate = new(9999, 12, 26);
    private CalendarData data;
    private DateOnly selectedDate = CalendarRules.Today;
    private DateOnly clockDate = CalendarRules.Today;
    private bool weekly = true;
    private bool updating;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private int lastMinute = -1;
    private readonly DispatcherTimer reminder = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly Dictionary<string, DateTime> notified = [];
    private ReminderWindow? reminderWindow;
    private Grid? nowLine;

    public MainWindow(CalendarData data)
    {
        this.data = data;
        updating = true;
        InitializeComponent();
        Width = Math.Max(MinWidth, Math.Min(Width, SystemParameters.WorkArea.Width - 24));
        Height = Math.Max(MinHeight, Math.Min(Height, SystemParameters.WorkArea.Height - 24));
        MiniCalendar.DisplayDateStart = CalendarRules.AsDateTime(MinDate);
        MiniCalendar.DisplayDateEnd = CalendarRules.AsDateTime(MaxDate);
        DateHeader.Margin = new Thickness(0, 0, SystemParameters.VerticalScrollBarWidth, 0);
        updating = false;
        RefreshFilters();
        Refresh();
        Loaded += (_, _) =>
        {
            TimeScroll.ScrollToVerticalOffset(FirstHour * 60 * MinuteHeight);
            clock.Start();
            reminder.Start();
            CheckReminders();
        };
        clock.Tick += (_, _) => UpdateClock();
        reminder.Tick += (_, _) => CheckReminders();
        Closed += (_, _) => { clock.Stop(); reminder.Stop(); reminderWindow?.Close(); };
    }

    private void Refresh()
    {
        updating = true;
        var date = CalendarRules.AsDateTime(selectedDate);
        MiniCalendar.SelectedDate = date;
        MiniCalendar.DisplayDate = date;
        WeekView.IsChecked = weekly;
        DayView.IsChecked = !weekly;
        ThemeButton.Content = data.DarkMode ? "Giao diện sáng" : "Giao diện tối";
        updating = false;
        RefreshGoals();
        RenderSchedule();
    }

    private void RefreshFilters()
    {
        updating = true;
        var goal = (GoalFilter.SelectedItem as GoalChoice)?.Id;
        var color = (GroupFilter.SelectedItem as ColorGroup)?.Hex;
        GoalFilter.ItemsSource = new[] { new GoalChoice(null, "Tất cả mục tiêu") }
            .Concat(data.Goals.Select(item => new GoalChoice(item.Id, item.Title))).ToList();
        GoalFilter.SelectedIndex = 0;
        if (goal.HasValue && data.Goals.Any(item => item.Id == goal)) GoalFilter.SelectedValue = goal;
        var colors = new[] { new ColorGroup("Tất cả màu", "Transparent") }.Concat(CalendarRules.Groups)
            .Concat(data.TaskSeries.Select(item => new ColorGroup("Màu tùy chỉnh", item.ColorHex)))
            .Concat(data.TaskOverrides.Values.Where(item => item.ColorHex is not null)
                .Select(item => new ColorGroup("Màu tùy chỉnh", item.ColorHex!)))
            .DistinctBy(item => item.Hex, StringComparer.OrdinalIgnoreCase).ToList();
        GroupFilter.ItemsSource = colors;
        GroupFilter.SelectedItem = colors.FirstOrDefault(item => item.Hex.Equals(color, StringComparison.OrdinalIgnoreCase)) ?? colors[0];
        updating = false;
    }

    private void RefreshGoals()
    {
        GoalCards.Children.Clear();
        if (data.Goals.Count == 0)
        {
            GoalCards.Children.Add(Label("Chưa có mục tiêu.", "Muted", 12));
            return;
        }

        foreach (var goal in data.Goals)
        {
            var (done, total) = CalendarRules.Progress(data, goal, selectedDate);
            var color = App.Brush(goal.ColorHex);
            var body = new StackPanel();
            var top = new DockPanel();
            var edit = new Button { Content = "⋯", Width = 27, MinHeight = 21, Padding = new Thickness(0), ToolTip = "Sửa hoặc xóa mục tiêu" };
            edit.SetResourceReference(StyleProperty, "QuietButton");
            AutomationProperties.SetName(edit, $"Sửa mục tiêu {goal.Title}");
            edit.Click += (_, _) => EditGoal(goal);
            DockPanel.SetDock(edit, Dock.Right);
            top.Children.Add(edit);
            top.Children.Add(new Ellipse { Fill = color, Width = 8, Height = 8, Margin = new Thickness(0, 0, 7, 0) });
            var title = Label(goal.Title, "Ink", 13, FontWeights.SemiBold);
            title.VerticalAlignment = VerticalAlignment.Center;
            top.Children.Add(title);
            body.Children.Add(top);
            var details = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var count = Label($"{done}/{total}", "Muted", 11);
            DockPanel.SetDock(count, Dock.Right);
            details.Children.Add(count);
            details.Children.Add(Label(GoalEditor.ScopeLabel(goal.Scope), "Muted", 11));
            body.Children.Add(details);
            body.Children.Add(new ProgressBar { Height = 5, Maximum = Math.Max(1, total), Value = done, Foreground = color });
            var card = new Border
            {
                Child = body, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 9, 7),
                Margin = new Thickness(0, 0, 0, 7), BorderThickness = new Thickness(1),
                ToolTip = goal.Description ?? goal.Title
            };
            card.SetResourceReference(Border.BackgroundProperty, "Surface");
            card.SetResourceReference(Border.BorderBrushProperty, "Line");
            GoalCards.Children.Add(card);
        }
    }

    private void RenderSchedule()
    {
        var first = weekly ? CalendarRules.Monday(selectedDate) : selectedDate;
        int count = weekly ? 7 : 1;
        var last = first.AddDays(count - 1);
        var today = CalendarRules.Today;
        PeriodTitle.Text = first.Month == last.Month ? $"Tháng {first.Month}, {first.Year}" :
            first.Year == last.Year ? $"Tháng {first.Month} – {last.Month}, {first.Year}" :
            $"{first:MM/yyyy} – {last:MM/yyyy}";

        ConfigureColumns(DateHeader, count);
        ConfigureColumns(TimeGrid, count);
        var gutter = WrapColumn("Shell");
        gutter.Child = Label("Giờ", "Muted", 11);
        ((TextBlock)gutter.Child).HorizontalAlignment = HorizontalAlignment.Center;
        ((TextBlock)gutter.Child).VerticalAlignment = VerticalAlignment.Center;
        DateHeader.Children.Add(gutter);
        TimeGrid.Children.Add(BuildTimeLabels());
        nowLine = null;

        var goal = (GoalFilter.SelectedItem as GoalChoice)?.Id;
        var color = (GroupFilter.SelectedItem as ColorGroup)?.Hex;
        var items = CalendarRules.Expand(data, first, last).Where(item => (!goal.HasValue || item.GoalId == goal) &&
            (color is null or "Transparent" || item.ColorHex.Equals(color, StringComparison.OrdinalIgnoreCase))).ToLookup(item => item.Date);

        for (int index = 0; index < count; index++)
        {
            var date = first.AddDays(index);
            bool isToday = date == today;
            var header = BuildDayHeader(date, isToday);
            Grid.SetColumn(header, index + 1);
            DateHeader.Children.Add(header);
            var column = BuildDay(date, isToday, items[date].ToList());
            Grid.SetColumn(column, index + 1);
            TimeGrid.Children.Add(column);
        }
        PositionNow(DateTime.Now);
    }

    private static void ConfigureColumns(Grid grid, int count)
    {
        grid.Children.Clear();
        grid.ColumnDefinitions.Clear();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(GutterWidth) });
        for (int index = 0; index < count; index++) grid.ColumnDefinitions.Add(new ColumnDefinition());
    }

    private Border BuildDayHeader(DateOnly date, bool today)
    {
        var body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var name = Label(CalendarRules.DayLabels[Array.IndexOf(CalendarRules.Weekdays, date.DayOfWeek)], today ? "Accent" : "Muted", 11, FontWeights.SemiBold);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(name);
        var number = Label(date.Day.ToString(CultureInfo.CurrentCulture), today ? "PrimaryText" : "Ink", 18, FontWeights.SemiBold);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        number.VerticalAlignment = VerticalAlignment.Center;
        var badge = new Border { Width = 31, Height = 31, CornerRadius = new CornerRadius(15), Child = number, Margin = new Thickness(0, 2, 0, 0) };
        if (today) badge.SetResourceReference(Border.BackgroundProperty, "Primary");
        body.Children.Add(badge);
        var header = WrapColumn(today ? "TodaySurface" : "Surface");
        header.Child = body;
        header.ToolTip = $"{date:dd/MM/yyyy}";
        return header;
    }

    private static Border WrapColumn(string background)
    {
        var border = new Border { BorderThickness = new Thickness(0, 0, 1, 0) };
        border.SetResourceReference(Border.BackgroundProperty, background);
        border.SetResourceReference(Border.BorderBrushProperty, "Line");
        return border;
    }

    private static Border BuildTimeLabels()
    {
        var canvas = new Canvas { Height = 1440 * MinuteHeight + 17 };
        for (int hour = 0; hour <= 24; hour++)
        {
            var label = Label(CalendarRules.FormatTime(hour * 60), "Muted", 11);
            Canvas.SetTop(label, hour * 60 * MinuteHeight + 1);
            Canvas.SetRight(label, 9);
            canvas.Children.Add(label);
        }
        var border = WrapColumn("Shell");
        border.Child = canvas;
        return border;
    }

    private Border BuildDay(DateOnly date, bool today, IReadOnlyList<Occurrence> items)
    {
        var column = WrapColumn(today ? "TodaySurface" : "Surface");
        var cells = new Canvas { Height = 1440 * MinuteHeight + 17, ClipToBounds = true };
        column.Child = cells;
        for (int slot = 0; slot <= 48; slot++)
        {
            int start = slot * 30;
            var cell = new Border { Height = slot == 48 ? 1 : 30 * MinuteHeight, BorderThickness = new Thickness(0, 1, 0, 0) };
            MatchWidth(cell, cells);
            cell.SetResourceReference(Border.BorderBrushProperty, slot % 2 == 0 ? "Line" : "HalfLine");
            cell.Background = Brushes.Transparent;
            if (slot < 48)
            {
                cell.Cursor = Cursors.Hand;
                cell.MouseEnter += (_, _) => cell.SetResourceReference(Border.BackgroundProperty, "Hover");
                cell.MouseLeave += (_, _) => cell.Background = Brushes.Transparent;
                cell.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    CreateTask(date, start, Math.Min(start + 60, 1440));
                };
            }
            Canvas.SetTop(cell, start * MinuteHeight);
            cells.Children.Add(cell);
        }

        foreach (var cluster in ScheduleLayout.Pack(items))
        {
            var layer = new Grid { Height = (cluster.End - cluster.Start) * MinuteHeight };
            // Blank parts of a cluster stay transparent to hit testing so the time cells remain clickable.
            MatchWidth(layer, cells);
            for (int lane = 0; lane < cluster.Width; lane++) layer.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (var (item, lane) in cluster.Items)
            {
                var card = BuildTaskCard(item);
                card.VerticalAlignment = VerticalAlignment.Top;
                card.Margin = new Thickness(2, (item.Start - cluster.Start) * MinuteHeight + 1, 2, 0);
                card.Height = Math.Max(1, (item.End - item.Start) * MinuteHeight - 2);
                Grid.SetColumn(card, lane);
                layer.Children.Add(card);
            }
            Canvas.SetTop(layer, cluster.Start * MinuteHeight);
            cells.Children.Add(layer);
        }

        if (today)
        {
            nowLine = new Grid { Height = 8, IsHitTestVisible = false };
            MatchWidth(nowLine, cells);
            var line = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Center };
            line.SetResourceReference(Border.BackgroundProperty, "Now");
            nowLine.Children.Add(line);
            var dot = new Ellipse { Width = 8, Height = 8, HorizontalAlignment = HorizontalAlignment.Left };
            dot.SetResourceReference(Shape.FillProperty, "Now");
            nowLine.Children.Add(dot);
            cells.Children.Add(nowLine);
        }
        return column;
    }

    private Border BuildTaskCard(Occurrence item)
    {
        var group = CalendarRules.Groups.FirstOrDefault(group => group.Hex.Equals(item.ColorHex, StringComparison.OrdinalIgnoreCase))?.Name ?? "Màu tùy chỉnh";
        var goal = data.Goals.FirstOrDefault(goal => goal.Id == item.GoalId)?.Title;
        var color = App.Brush(item.ColorHex);
        var baseColor = ((SolidColorBrush)FindResource("Surface")).Color;
        var tint = Color.FromRgb(Blend(baseColor.R, color.Color.R), Blend(baseColor.G, color.Color.G), Blend(baseColor.B, color.Color.B));
        var body = new Grid { Background = new SolidColorBrush(tint) };
        var hit = new Button { Padding = new Thickness(0), MinHeight = 0, Focusable = true };
        hit.SetResourceReference(StyleProperty, "QuietButton");
        hit.Click += (_, _) => OpenTask(item);
        AutomationProperties.SetName(hit, $"Sửa task {item.Title}, {item.Hours}");
        body.Children.Add(hit);
        var shortBlock = item.End - item.Start < 35;
        var tinyBlock = item.End - item.Start < 17;
        var text = new StackPanel { Margin = new Thickness(5, tinyBlock ? 0 : 3, 4, 0), IsHitTestVisible = false };
        var title = Label(item.Title, "Ink", 12, FontWeights.SemiBold);
        title.Margin = new Thickness(20, 0, 0, 0);
        if (item.Completed) title.TextDecorations = TextDecorations.Strikethrough;
        text.Children.Add(title);
        if (!tinyBlock) text.Children.Add(Label(shortBlock ? $"{item.Hours}  ·  {goal ?? group}" : item.Hours, "Muted", 10));
        if (!shortBlock) text.Children.Add(Label(goal ?? group, "Muted", 10));
        text.Opacity = item.Completed ? 0.58 : 1;
        body.Children.Add(text);
        var check = new CheckBox
        {
            IsChecked = item.Completed, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(5, tinyBlock ? 0 : 4, 0, 0), ToolTip = "Đánh dấu hoàn thành", Opacity = item.Completed ? 0.67 : 1
        };
        AutomationProperties.SetName(check, $"Hoàn thành {item.Title} ngày {item.Date:dd/MM/yyyy}");
        check.Click += (_, _) =>
        {
            bool done = check.IsChecked == true;
            if (!Commit(next =>
                {
                    next.TaskOverrides.TryGetValue(item.Key, out var change);
                    SetOverride(next, item.Key, (change ?? new TaskOverride()) with { Completed = done ? true : null });
                })) check.IsChecked = item.Completed;
        };
        body.Children.Add(check);
        var card = new Border
        {
            Child = body, BorderBrush = color, BorderThickness = new Thickness(3, 0, 0, 0), ClipToBounds = true,
            Opacity = item.Completed ? 0.82 : 1,
            CornerRadius = new CornerRadius(5), ToolTip = $"{item.Title}\n{item.Hours}  •  {group}" +
                (goal is null ? "" : $"  •  {goal}") + (string.IsNullOrWhiteSpace(item.Note) ? "" : $"\n{item.Note}")
        };
        card.MouseEnter += (_, _) => body.Opacity = 0.82;
        card.MouseLeave += (_, _) => body.Opacity = 1;
        return card;
    }

    private static byte Blend(byte source, byte target) => (byte)(source * 0.82 + target * 0.18);

    private static void MatchWidth(FrameworkElement element, FrameworkElement source) =>
        element.SetBinding(WidthProperty, new Binding(nameof(ActualWidth)) { Source = source });

    internal static TextBlock Label(string text, string brush, double size, FontWeight? weight = null)
    {
        var label = new TextBlock { Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
        label.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return label;
    }

    private void PositionNow(DateTime now)
    {
        if (nowLine is not null) Canvas.SetTop(nowLine, (now.Hour * 60 + now.Minute) * MinuteHeight - 4);
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        var date = DateOnly.FromDateTime(now);
        if (clockDate != date)
        {
            clockDate = date;
            RenderSchedule();
        }
        if (lastMinute == now.Minute) return;
        lastMinute = now.Minute;
        PositionNow(now);
    }

    private void CheckReminders()
    {
        if (!data.RemindersEnabled) return;
        var now = DateTime.Now;
        var through = now.AddMinutes(5);
        var upcoming = new List<Occurrence>();
        foreach (var item in CalendarRules.Expand(data, DateOnly.FromDateTime(now), DateOnly.FromDateTime(through)))
        {
            var begins = CalendarRules.AsDateTime(item.Date).AddMinutes(item.Start);
            if (item.Completed || !item.Notify || begins <= now || begins > through || notified.ContainsKey(item.Key)) continue;
            notified[item.Key] = begins;
            upcoming.Add(item);
        }
        foreach (var key in notified.Where(pair => pair.Value.Date < now.Date).Select(pair => pair.Key).ToArray()) notified.Remove(key);
        if (upcoming.Count == 0) return;
        if (reminderWindow is null)
        {
            reminderWindow = new ReminderWindow();
            reminderWindow.Closed += (_, _) => reminderWindow = null;
            reminderWindow.Show();
        }
        reminderWindow.Add(upcoming);
        SystemSounds.Asterisk.Play();
    }

    private void SetDate(DateOnly date)
    {
        selectedDate = date < MinDate ? MinDate : date > MaxDate ? MaxDate : date;
        Refresh();
    }

    private void Navigate(int direction) => SetDate(DateOnly.FromDayNumber(Math.Clamp(
        selectedDate.DayNumber + direction * (weekly ? 7 : 1), MinDate.DayNumber, MaxDate.DayNumber)));

    private void Previous(object sender, RoutedEventArgs e) => Navigate(-1);
    private void Next(object sender, RoutedEventArgs e) => Navigate(1);
    private void GoToday(object sender, RoutedEventArgs e) => SetDate(CalendarRules.Today);
    private void ShowWeek(object sender, RoutedEventArgs e) { weekly = true; Refresh(); }
    private void ShowDay(object sender, RoutedEventArgs e) { weekly = false; Refresh(); }
    private void SelectDate(object sender, SelectionChangedEventArgs e)
    {
        if (!updating && MiniCalendar.SelectedDate is { } day)
            SetDate(DateOnly.FromDateTime(day));
    }
    private void FilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!updating) RenderSchedule();
    }
    private void ToggleSidebar(object sender, RoutedEventArgs e)
    {
        bool expand = Sidebar.Visibility != Visibility.Visible;
        Sidebar.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
        SidebarColumn.Width = new GridLength(expand ? SidebarWidth : 0);
    }
    private void ToggleTheme(object sender, RoutedEventArgs e) => Commit(next => next.DarkMode = !next.DarkMode);

    private void CreateFromHeader(object sender, RoutedEventArgs e) => CreateTask(selectedDate, 8 * 60, 9 * 60);

    private void CreateTask(DateOnly date, int start, int end)
    {
        var editor = new TaskEditor(data, date, start, end) { Owner = this };
        if (editor.ShowDialog() != true || editor.Result is not { } task) return;
        Commit(next => next.TaskSeries.Add(task));
    }

    private void OpenTask(Occurrence item)
    {
        bool single = false;
        if (TaskActions.HasMultiple(item.Series))
        {
            var dialog = new TaskActions(item) { Owner = this };
            if (dialog.ShowDialog() != true) return;
            single = dialog.Single;
            if (dialog.DeleteRequested) { DeleteTask(item, single); return; }
        }
        var series = item.Series;
        int start = item.Start, end = item.End;
        if (!single)
        {
            CalendarRules.TryTime(series.StartTime, out start);
            CalendarRules.TryTime(series.EndTime, out end);
        }
        var editor = new TaskEditor(data, item.Date, start, end, series, single ? item : null) { Owner = this };
        if (editor.ShowDialog() != true) return;
        if (editor.DeleteRequested) { DeleteTask(item, single); return; }
        if (editor.OccurrenceChange is { } change) Commit(next => SetOverride(next, item.Key, change));
        else if (editor.Result is { } revised) Commit(next => ReplaceSeries(next, series, revised));
    }

    private static void ReplaceSeries(CalendarData next, TaskSeries original, TaskSeries revised)
    {
        next.TaskSeries[next.TaskSeries.FindIndex(item => item.Id == revised.Id)] = revised;
        bool changedHours = original.StartTime != revised.StartTime || original.EndTime != revised.EndTime;
        bool changedGoal = original.GoalId != revised.GoalId;
        foreach (var key in SeriesKeys(next, revised.Id))
        {
            var date = DateOnly.ParseExact(key[37..], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (!CalendarRules.Applies(revised, date)) { next.TaskOverrides.Remove(key); continue; }
            var change = next.TaskOverrides[key];
            SetOverride(next, key, change with
            {
                Title = original.Title == revised.Title ? change.Title : null,
                Note = original.Note == revised.Note ? change.Note : null,
                StartTime = changedHours ? null : change.StartTime,
                EndTime = changedHours ? null : change.EndTime,
                GoalId = changedGoal ? null : change.GoalId,
                GoalChanged = changedGoal ? null : change.GoalChanged,
                ColorHex = original.ColorHex.Equals(revised.ColorHex, StringComparison.OrdinalIgnoreCase) ? change.ColorHex : null,
                Notify = original.Notify == revised.Notify ? change.Notify : null
            });
        }
    }

    private void DeleteTask(Occurrence item, bool single)
    {
        var title = single ? $"Xóa buổi ngày {item.Date:dd/MM/yyyy}?" : "Xóa task này?";
        if (!single && TaskActions.HasMultiple(item.Series)) title = "Xóa tất cả các buổi trong chuỗi?";
        if (!Confirm(title, item.Title, "Xóa")) return;
        Commit(next =>
        {
            if (single)
            {
                next.TaskOverrides[item.Key] = new TaskOverride(Deleted: true);
                return;
            }
            next.TaskSeries.RemoveAll(series => series.Id == item.Series.Id);
            foreach (var key in SeriesKeys(next, item.Series.Id)) next.TaskOverrides.Remove(key);
        });
    }

    private static string[] SeriesKeys(CalendarData data, Guid id) =>
        data.TaskOverrides.Keys.Where(key => key.StartsWith($"{id}_", StringComparison.Ordinal)).ToArray();

    private static void SetOverride(CalendarData data, string key, TaskOverride change)
    {
        if (change == new TaskOverride()) data.TaskOverrides.Remove(key);
        else data.TaskOverrides[key] = change;
    }

    private void AddGoal(object sender, RoutedEventArgs e) => EditGoal(null);

    private void EditGoal(Goal? goal)
    {
        var editor = new GoalEditor(goal) { Owner = this };
        if (editor.ShowDialog() != true) return;
        if (editor.DeleteRequested && goal is not null)
        {
            if (!Confirm("Xóa mục tiêu?", "Các task đã gắn sẽ được giữ lại và bỏ liên kết với mục tiêu này.", "Xóa")) return;
            Commit(next =>
            {
                next.Goals.RemoveAll(item => item.Id == goal.Id);
                for (int index = 0; index < next.TaskSeries.Count; index++)
                {
                    var series = next.TaskSeries[index];
                    if (series.GoalId == goal.Id) next.TaskSeries[index] = series with { GoalId = null };
                }
                foreach (var key in next.TaskOverrides.Keys.ToArray())
                {
                    var change = next.TaskOverrides[key];
                    if (change.GoalId == goal.Id) next.TaskOverrides[key] = change with { GoalId = null, GoalChanged = true };
                }
            });
        }
        else if (editor.Result is { } revised) Commit(next =>
        {
            int index = next.Goals.FindIndex(item => item.Id == revised.Id);
            if (index < 0) next.Goals.Add(revised);
            else next.Goals[index] = revised;
        });
    }

    private void OpenSettings(object sender, RoutedEventArgs e) => new SettingsWindow(this).ShowDialog();

    internal bool RemindersEnabled => data.RemindersEnabled;
    internal bool ChangeReminders(bool value, Window owner) => Commit(next => next.RemindersEnabled = value, owner: owner);

    internal void Export(Window owner)
    {
        var file = new SaveFileDialog { Title = "Xuất dữ liệu lịch", Filter = "Tệp JSON (*.json)|*.json", FileName = "lich-ca-nhan.json", DefaultExt = ".json" };
        if (file.ShowDialog(owner) != true) return;
        try
        {
            CalendarStore.Write(data, file.FileName);
            new NoticeWindow("Đã xuất dữ liệu", file.FileName) { Owner = owner }.ShowDialog();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { ShowError("Không thể xuất dữ liệu", error, owner); }
    }

    internal bool Import(Window owner)
    {
        var file = new OpenFileDialog { Title = "Nhập dữ liệu lịch", Filter = "Tệp JSON (*.json)|*.json", CheckFileExists = true };
        if (file.ShowDialog(owner) != true) return false;
        try
        {
            var incoming = CalendarStore.Read(file.FileName);
            if (!Confirm("Thay dữ liệu hiện tại?", $"Tệp chứa {incoming.Goals.Count} mục tiêu và {incoming.TaskSeries.Count} lịch task.", "Thay dữ liệu", owner)) return false;
            CalendarStore.Write(incoming, CalendarStore.DataPath);
            ApplyData(incoming);
            return true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        { ShowError("Không thể nhập dữ liệu", error, owner); return false; }
    }

    private bool Commit(Action<CalendarData> mutate, Window? owner = null)
    {
        var next = new CalendarData
        {
            Goals = [.. data.Goals], TaskSeries = [.. data.TaskSeries], TaskOverrides = new(data.TaskOverrides),
            DarkMode = data.DarkMode, RemindersEnabled = data.RemindersEnabled
        };
        mutate(next);
        try { CalendarStore.Write(next, CalendarStore.DataPath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { ShowError("Không thể lưu dữ liệu", error, owner); return false; }
        ApplyData(next);
        return true;
    }

    private void ApplyData(CalendarData next)
    {
        if (next.DarkMode != data.DarkMode) App.ApplyTheme(next.DarkMode);
        if (!next.RemindersEnabled) reminderWindow?.Close();
        data = next;
        RefreshFilters();
        Refresh();
    }

    private bool Confirm(string title, string text, string action, Window? owner = null) =>
        new NoticeWindow(title, text, action) { Owner = owner ?? this }.ShowDialog() == true;

    private void ShowError(string title, Exception error, Window? owner = null) =>
        new NoticeWindow(title, error.Message) { Owner = owner ?? this }.ShowDialog();

    private void OnShortcut(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || Keyboard.FocusedElement is TextBoxBase) return;
        switch (e.Key)
        {
            case Key.N: CreateFromHeader(this, e); break;
            case Key.T: GoToday(this, e); break;
            case Key.W: ShowWeek(this, e); break;
            case Key.D: ShowDay(this, e); break;
            default: return;
        }
        e.Handled = true;
    }
}
