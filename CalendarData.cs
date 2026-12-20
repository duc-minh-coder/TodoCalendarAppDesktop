using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TodoCalendarApp;

public sealed record Goal(Guid Id, string Title, string? Description, string ColorHex, string Scope, DateTime CreatedAt);

public sealed record TaskSeries(Guid Id, string Title, string? Note, Guid? GoalId, string ColorHex,
    string StartTime, string EndTime, List<DayOfWeek> DaysOfWeek, bool RepeatWeekly,
    DateOnly StartDate, DateOnly? EndDate, bool Notify);

public sealed record TaskOverride(bool? Completed = null, bool? Deleted = null, string? Title = null,
    string? Note = null, string? StartTime = null, string? EndTime = null, Guid? GoalId = null,
    bool? GoalChanged = null, string? ColorHex = null, bool? Notify = null);

public sealed class CalendarData
{
    public List<Goal> Goals { get; set; } = [];
    public List<TaskSeries> TaskSeries { get; set; } = [];
    public Dictionary<string, TaskOverride> TaskOverrides { get; set; } = [];
    public bool DarkMode { get; set; } = true;
    public bool RemindersEnabled { get; set; } = true;
}

public sealed record Occurrence(TaskSeries Series, DateOnly Date, string Title, string? Note, Guid? GoalId,
    string ColorHex, int Start, int End, bool Notify, bool Completed)
{
    public string Key => CalendarRules.Key(Series.Id, Date);
    public string Hours => $"{CalendarRules.FormatTime(Start)} – {CalendarRules.FormatTime(End)}";
}

public sealed record ColorGroup(string Name, string Hex);

public static class CalendarRules
{
    public static readonly DayOfWeek[] Weekdays =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
         DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];
    public static readonly string[] DayLabels = ["T2", "T3", "T4", "T5", "T6", "T7", "CN"];
    public static readonly ColorGroup[] Groups =
        [new("Code", "#818CF8"), new("Học tập", "#38BDF8"), new("Sức khỏe", "#34D399"),
         new("Dự án", "#FBBF24"), new("Cá nhân", "#F472B6"), new("Việc nhà", "#FB923C")];

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    public static DateOnly Monday(DateOnly date) => date.AddDays(-((int)date.DayOfWeek + 6) % 7);
    public static DateOnly Sunday(DateOnly date) => DateOnly.FromDayNumber(Math.Min(Monday(date).DayNumber + 6, DateOnly.MaxValue.DayNumber));
    public static DateTime AsDateTime(DateOnly date) => date.ToDateTime(TimeOnly.MinValue);
    public static string Key(Guid id, DateOnly date) => FormattableString.Invariant($"{id}_{date:yyyy-MM-dd}");
    public static string FormatTime(int minutes) => FormattableString.Invariant($"{minutes / 60:00}:{minutes % 60:00}");

    public static bool TryTime(string? text, out int minutes)
    {
        if (text?.Trim() == "24:00")
        {
            minutes = 1440;
            return true;
        }

        bool parsed = TimeOnly.TryParseExact(text?.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var time);
        minutes = time.Hour * 60 + time.Minute;
        return parsed;
    }

    public static bool Applies(TaskSeries series, DateOnly date) => date >= series.StartDate &&
        (series.EndDate is null || date <= series.EndDate) &&
        (series.RepeatWeekly || Monday(date) == Monday(series.StartDate)) && series.DaysOfWeek.Contains(date.DayOfWeek);

    public static bool IsColor(string? color) => color is { Length: 7 } && color[0] == '#' &&
        color.Skip(1).All(Uri.IsHexDigit);

    public static IReadOnlyList<Occurrence> Expand(CalendarData data, DateOnly first, DateOnly last)
    {
        var result = new List<Occurrence>();
        for (int day = first.DayNumber; day <= last.DayNumber; day++)
        {
            var date = DateOnly.FromDayNumber(day);
            foreach (var series in data.TaskSeries)
            {
                if (!Applies(series, date)) continue;
                data.TaskOverrides.TryGetValue(Key(series.Id, date), out var change);
                if (change?.Deleted == true || !TryTime(change?.StartTime ?? series.StartTime, out var start) ||
                    !TryTime(change?.EndTime ?? series.EndTime, out var end) || end <= start) continue;

                result.Add(new Occurrence(series, date, change?.Title ?? series.Title, change?.Note ?? series.Note,
                    change?.GoalChanged == true ? change.GoalId : series.GoalId, change?.ColorHex ?? series.ColorHex,
                    start, end, change?.Notify ?? series.Notify, change?.Completed == true));
            }
        }
        return result.OrderBy(item => item.Date).ThenBy(item => item.Start).ThenByDescending(item => item.End).ToList();
    }

    public static (int Done, int Total) Progress(CalendarData data, Goal goal, DateOnly date)
    {
        if (goal.Scope is "day" or "week")
        {
            var first = goal.Scope == "day" ? date : Monday(date);
            var last = goal.Scope == "day" ? date : Sunday(first);
            var items = Expand(data, first, last).Where(item => item.GoalId == goal.Id).ToList();
            return (items.Count(item => item.Completed), items.Count);
        }

        int total = 0, done = 0;
        foreach (var series in data.TaskSeries)
        {
            var last = series.EndDate ?? (series.RepeatWeekly ? date : Sunday(series.StartDate));
            if (!series.RepeatWeekly && last > Sunday(series.StartDate)) last = Sunday(series.StartDate);
            if (last < series.StartDate) continue;
            if (series.GoalId == goal.Id)
            {
                foreach (var weekday in series.DaysOfWeek)
                {
                    int first = series.StartDate.DayNumber + ((int)weekday - (int)series.StartDate.DayOfWeek + 7) % 7;
                    if (first <= last.DayNumber) total += 1 + (last.DayNumber - first) / 7;
                }
            }

            foreach (var (key, change) in data.TaskOverrides)
            {
                if (!key.StartsWith($"{series.Id}_", StringComparison.Ordinal) ||
                    !DateOnly.TryParseExact(key[37..], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var occurrenceDate) || occurrenceDate > last || !Applies(series, occurrenceDate)) continue;
                if (series.GoalId == goal.Id) total--;
                if (change.Deleted == true || (change.GoalChanged == true ? change.GoalId : series.GoalId) != goal.Id) continue;
                total++;
                if (change.Completed == true) done++;
            }
        }
        return (done, total);
    }
}

public static class CalendarStore
{
    public static readonly string DataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TodoCalendarApp", "data.json");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static CalendarData Read(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        if (json.RootElement.ValueKind != JsonValueKind.Object ||
            !new[] { "Goals", "TaskSeries", "TaskOverrides" }.All(name => json.RootElement.EnumerateObject()
                .Any(property => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))))
            throw InvalidData();
        var data = json.RootElement.Deserialize<CalendarData>(JsonOptions) ?? throw InvalidData();
        Validate(data);
        return data;
    }

    public static void Write(CalendarData data, string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".todo-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(data, JsonOptions));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static InvalidDataException InvalidData() => new("Tệp JSON không đúng định dạng dữ liệu lịch.");

    private static void Validate(CalendarData data)
    {
        if (data.Goals is null || data.TaskSeries is null || data.TaskOverrides is null) throw InvalidData();
        var goals = new HashSet<Guid>();
        foreach (var goal in data.Goals)
        {
            if (goal is null || goal.Id == Guid.Empty || !goals.Add(goal.Id) || string.IsNullOrWhiteSpace(goal.Title) ||
                !CalendarRules.IsColor(goal.ColorHex) || goal.Scope is not ("day" or "week" or "general")) throw InvalidData();
        }

        var seriesById = new Dictionary<Guid, TaskSeries>();
        foreach (var series in data.TaskSeries)
        {
            if (series is null || series.Id == Guid.Empty || !seriesById.TryAdd(series.Id, series) ||
                string.IsNullOrWhiteSpace(series.Title) || !CalendarRules.IsColor(series.ColorHex) ||
                series.GoalId is { } goalId && !goals.Contains(goalId) || series.DaysOfWeek is not { Count: > 0 } ||
                series.DaysOfWeek.Distinct().Count() != series.DaysOfWeek.Count || series.DaysOfWeek.Any(day => !Enum.IsDefined(day)) ||
                series.StartDate == default || series.EndDate < series.StartDate ||
                !ValidHours(series.StartTime, series.EndTime)) throw InvalidData();
        }

        foreach (var (key, change) in data.TaskOverrides)
        {
            if (change is null || key.Length != 47 || !Guid.TryParseExact(key[..36], "D", out var id) ||
                !seriesById.TryGetValue(id, out var series) || !DateOnly.TryParseExact(key[37..], "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || key != CalendarRules.Key(id, date) ||
                change.Title is { } title && string.IsNullOrWhiteSpace(title) ||
                change.GoalId is { } goalId && !goals.Contains(goalId) ||
                change.ColorHex is { } color && !CalendarRules.IsColor(color) ||
                !ValidHours(change.StartTime ?? series.StartTime, change.EndTime ?? series.EndTime)) throw InvalidData();
        }
    }

    private static bool ValidHours(string start, string end) => CalendarRules.TryTime(start, out var from) &&
        CalendarRules.TryTime(end, out var to) && from < to;

    public static CalendarData Samples(DateOnly today)
    {
        var data = new CalendarData();
        var health = new Goal(Guid.NewGuid(), "Chăm sóc sức khỏe", "Dành thời gian vận động mỗi tuần.", CalendarRules.Groups[2].Hex, "week", DateTime.Now);
        var focus = new Goal(Guid.NewGuid(), "Học và làm sâu", "Tập trung vào việc quan trọng trong ngày.", CalendarRules.Groups[0].Hex, "day", DateTime.Now);
        data.Goals.AddRange([health, focus]);
        var monday = CalendarRules.Monday(today);
        var nearby = today.DayOfWeek == DayOfWeek.Sunday ? today.AddDays(-1) : today.AddDays(1);
        data.TaskSeries.AddRange([
            new(Guid.NewGuid(), "Vận động buổi sáng", "Đi bộ hoặc giãn cơ 30 phút.", health.Id, health.ColorHex,
                "07:00", "07:30", [today.DayOfWeek], false, monday, monday.AddDays(6), false),
            new(Guid.NewGuid(), "Tập trung làm việc", "Chọn một việc quan trọng nhất.", focus.Id, focus.ColorHex,
                "09:00", "10:30", [today.DayOfWeek], false, monday, monday.AddDays(6), false),
            new(Guid.NewGuid(), "Đọc và ghi chú", null, focus.Id, CalendarRules.Groups[1].Hex,
                "10:00", "11:00", [today.DayOfWeek], false, monday, monday.AddDays(6), false),
            new(Guid.NewGuid(), "Lên kế hoạch ngày mai", null, null, CalendarRules.Groups[4].Hex,
                "14:00", "15:00", [nearby.DayOfWeek], false, monday, monday.AddDays(6), false)
        ]);
        data.TaskOverrides[CalendarRules.Key(data.TaskSeries[0].Id, today)] = new(Completed: true);
        return data;
    }
}
