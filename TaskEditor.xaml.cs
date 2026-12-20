using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace TodoCalendarApp;

internal sealed record GoalChoice(Guid? Id, string Name);

public partial class TaskEditor : Window
{
    private readonly DateOnly week;
    private readonly TaskSeries? original;
    private readonly Occurrence? single;
    private readonly List<ToggleButton> days = [];
    public TaskSeries? Result { get; private set; }
    public TaskOverride? OccurrenceChange { get; private set; }
    public bool DeleteRequested { get; private set; }

    public TaskEditor(CalendarData data, DateOnly date, int start, int end, TaskSeries? original = null, Occurrence? single = null)
    {
        this.original = original;
        this.single = single;
        week = CalendarRules.Monday(date);
        InitializeComponent();
        MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height - 25);
        Title = Heading.Text = original is null ? "Tạo task" : "Sửa task";
        Context.Text = single is not null ? $"Chỉ buổi ngày {date:dd/MM/yyyy}" :
            $"Tuần {week:dd/MM} – {week.AddDays(6):dd/MM/yyyy}";
        DeleteButton.Visibility = original is null ? Visibility.Collapsed : Visibility.Visible;
        ScheduleFields.Visibility = single is null ? Visibility.Visible : Visibility.Collapsed;

        TitleInput.Text = single?.Title ?? original?.Title ?? "";
        NoteInput.Text = (single is null ? original?.Note : single.Note) ?? "";
        StartInput.Text = CalendarRules.FormatTime(start);
        EndInput.Text = CalendarRules.FormatTime(end);
        NotifyInput.IsChecked = single?.Notify ?? original?.Notify ?? true;

        GoalInput.ItemsSource = new[] { new GoalChoice(null, "Không gắn") }
            .Concat(data.Goals.Select(goal => new GoalChoice(goal.Id, goal.Title))).ToList();
        GoalInput.SelectedIndex = 0;
        if ((single is null ? original?.GoalId : single.GoalId) is { } goalId) GoalInput.SelectedValue = goalId;
        var color = single?.ColorHex ?? original?.ColorHex ?? CalendarRules.Groups[0].Hex;
        var colors = CalendarRules.Groups.ToList();
        if (!colors.Any(group => group.Hex.Equals(color, StringComparison.OrdinalIgnoreCase))) colors.Add(new("Màu tùy chỉnh", color));
        ColorInput.ItemsSource = colors;
        ColorInput.SelectedItem = colors.First(group => group.Hex.Equals(color, StringComparison.OrdinalIgnoreCase));

        for (int index = 0; index < CalendarRules.Weekdays.Length; index++)
        {
            var day = CalendarRules.Weekdays[index];
            var toggle = new ToggleButton
            {
                Content = CalendarRules.DayLabels[index], Padding = new Thickness(0),
                Margin = new Thickness(0, 0, index == 6 ? 0 : 5, 0),
                IsChecked = original?.DaysOfWeek.Contains(day) ?? (day == date.DayOfWeek)
            };
            days.Add(toggle);
            DayChoices.Children.Add(toggle);
        }

        FirstDate.SelectedDate = CalendarRules.AsDateTime(original?.StartDate ?? date);
        LastDate.SelectedDate = CalendarRules.AsDateTime(original?.EndDate ?? week.AddDays(6));
        FirstDate.DateValidationError += InvalidDate;
        LastDate.DateValidationError += InvalidDate;
        Indefinite.IsChecked = original is { RepeatWeekly: true, EndDate: null };
        Weekly.IsChecked = original?.RepeatWeekly == true;
        OneWeek.IsChecked = Weekly.IsChecked != true;
        RepeatChanged(this, new RoutedEventArgs());
        Loaded += (_, _) => { TitleInput.Focus(); TitleInput.SelectAll(); };
    }

    private void RepeatChanged(object sender, RoutedEventArgs e)
    {
        if (RepeatDates is null || LastDate is null || Indefinite is null) return;
        RepeatDates.Visibility = Weekly.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        LastDate.IsEnabled = Indefinite.IsChecked != true;
    }

    private void InvalidDate(object? sender, DatePickerDateValidationErrorEventArgs e) =>
        ShowError("Ngày chưa hợp lệ. Hãy chọn lại ngày trên lịch.");

    private void SaveTask(object sender, RoutedEventArgs e)
    {
        var title = TitleInput.Text.Trim();
        if (title.Length == 0) { ShowError("Hãy nhập tên task."); TitleInput.Focus(); return; }
        if (!CalendarRules.TryTime(StartInput.Text, out var start) || start >= 1440 || !CalendarRules.TryTime(EndInput.Text, out var end))
        { ShowError("Nhập giờ theo dạng HH:mm, ví dụ 08:30. Giờ kết thúc có thể là 24:00."); return; }
        if (end <= start) { ShowError("Giờ kết thúc phải sau giờ bắt đầu."); return; }

        var from = CalendarRules.FormatTime(start);
        var to = CalendarRules.FormatTime(end);
        var note = NoteInput.Text.Trim();
        var goal = (GoalInput.SelectedItem as GoalChoice)?.Id;
        var color = ((ColorGroup)ColorInput.SelectedItem).Hex;
        var notify = NotifyInput.IsChecked == true;

        if (single is not null)
        {
            var series = single.Series;
            CalendarRules.TryTime(series.StartTime, out var baseStart);
            CalendarRules.TryTime(series.EndTime, out var baseEnd);
            var changedTime = start != baseStart || end != baseEnd;
            OccurrenceChange = new TaskOverride(
                Completed: single.Completed ? true : null, Title: title == series.Title ? null : title,
                Note: note == (series.Note ?? "") ? null : note, StartTime: changedTime ? from : null,
                EndTime: changedTime ? to : null, GoalId: goal != series.GoalId ? goal : null,
                GoalChanged: goal != series.GoalId ? true : null,
                ColorHex: color.Equals(series.ColorHex, StringComparison.OrdinalIgnoreCase) ? null : color,
                Notify: notify != series.Notify ? notify : null);
            DialogResult = true;
            return;
        }

        var selected = CalendarRules.Weekdays.Where((_, index) => days[index].IsChecked == true).ToList();
        if (selected.Count == 0) { ShowError("Hãy chọn ít nhất một ngày trong tuần."); return; }
        bool repeat = Weekly.IsChecked == true;
        DateOnly first = week;
        DateOnly? last = week.AddDays(6);
        if (repeat)
        {
            if (FirstDate.SelectedDate is not { } startDate) { ShowError("Hãy chọn ngày bắt đầu lặp."); return; }
            first = DateOnly.FromDateTime(startDate);
            if (Indefinite.IsChecked == true) last = null;
            else
            {
                if (LastDate.SelectedDate is not { } endDate) { ShowError("Hãy chọn ngày kết thúc lặp."); return; }
                last = DateOnly.FromDateTime(endDate);
                if (last < first) { ShowError("Ngày kết thúc lặp phải cùng ngày hoặc sau ngày bắt đầu."); return; }
                if (!selected.Any(day => first.DayNumber + ((int)day - (int)first.DayOfWeek + 7) % 7 <= last.Value.DayNumber))
                { ShowError("Phạm vi lặp chưa chứa ngày nào đã chọn."); return; }
            }
        }

        Result = new TaskSeries(original?.Id ?? Guid.NewGuid(), title, note.Length == 0 ? null : note,
            goal, color, from, to, selected, repeat, first, last, notify);
        DialogResult = true;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void RequestDelete(object sender, RoutedEventArgs e)
    {
        DeleteRequested = true;
        DialogResult = true;
    }

    private void CloseOnEscape(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        DialogResult = false;
    }
}
