using System.Windows;

namespace TodoCalendarApp;

public partial class GoalEditor : Window
{
    private sealed record ScopeChoice(string Id, string Name);
    private readonly Goal? original;
    public Goal? Result { get; private set; }
    public bool DeleteRequested { get; private set; }

    public GoalEditor(Goal? goal)
    {
        original = goal;
        InitializeComponent();
        Title = Heading.Text = goal is null ? "Thêm mục tiêu" : "Sửa mục tiêu";
        DeleteButton.Visibility = goal is null ? Visibility.Collapsed : Visibility.Visible;
        GoalTitle.Text = goal?.Title ?? "";
        DescriptionInput.Text = goal?.Description ?? "";
        ScopeInput.ItemsSource = new[] { "day", "week", "general" }.Select(scope => new ScopeChoice(scope, ScopeLabel(scope))).ToArray();
        ScopeInput.SelectedValue = goal?.Scope ?? "week";
        var color = goal?.ColorHex ?? CalendarRules.Groups[0].Hex;
        var colors = CalendarRules.Groups.ToList();
        if (!colors.Any(group => group.Hex.Equals(color, StringComparison.OrdinalIgnoreCase))) colors.Add(new("Màu tùy chỉnh", color));
        ColorInput.ItemsSource = colors;
        ColorInput.SelectedItem = colors.First(group => group.Hex.Equals(color, StringComparison.OrdinalIgnoreCase));
        Loaded += (_, _) => { GoalTitle.Focus(); GoalTitle.SelectAll(); };
    }

    internal static string ScopeLabel(string scope) => scope switch
    {
        "day" => "Hàng ngày",
        "week" => "Hàng tuần",
        _ => "Dài hạn"
    };

    private void SaveGoal(object sender, RoutedEventArgs e)
    {
        var name = GoalTitle.Text.Trim();
        if (name.Length == 0) { ErrorText.Visibility = Visibility.Visible; GoalTitle.Focus(); return; }
        var description = DescriptionInput.Text.Trim();
        Result = new Goal(original?.Id ?? Guid.NewGuid(), name, description.Length == 0 ? null : description,
            ((ColorGroup)ColorInput.SelectedItem).Hex, (string)ScopeInput.SelectedValue, original?.CreatedAt ?? DateTime.Now);
        DialogResult = true;
    }

    private void RequestDelete(object sender, RoutedEventArgs e)
    {
        DeleteRequested = true;
        DialogResult = true;
    }
}
