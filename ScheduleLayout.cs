namespace TodoCalendarApp;

internal sealed record ScheduleCluster(int Start, int End, int Width, List<(Occurrence Item, int Lane)> Items);

internal static class ScheduleLayout
{
    public static IEnumerable<ScheduleCluster> Pack(IReadOnlyList<Occurrence> ordered)
    {
        var laneEnds = new List<int>();
        var items = new List<(Occurrence, int)>();
        int first = 0, last = 0;
        foreach (var item in ordered)
        {
            if (item.Start >= last && items.Count > 0)
            {
                yield return new ScheduleCluster(first, last, laneEnds.Count, items);
                items = [];
                laneEnds.Clear();
            }

            if (items.Count == 0) first = item.Start;
            int lane = laneEnds.FindIndex(end => end <= item.Start);
            if (lane < 0)
            {
                lane = laneEnds.Count;
                laneEnds.Add(item.End);
            }
            else laneEnds[lane] = item.End;
            items.Add((item, lane));
            last = Math.Max(last, item.End);
        }
        if (items.Count > 0) yield return new ScheduleCluster(first, last, laneEnds.Count, items);
    }
}
