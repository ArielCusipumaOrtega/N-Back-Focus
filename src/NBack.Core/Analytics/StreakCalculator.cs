namespace NBack.Core.Analytics;

public sealed record StreakSummary(
    int CurrentStreakDays,
    int LongestStreakDays,
    int BlocksCompletedToday,
    int TotalActiveDays);

public sealed record DailyActivityPoint(
    DateOnly Date,
    int SessionCount);

/// <summary>
/// Calcula rachas diarias (en zona horaria local), bloques del día y mapa de calor de 90 días.
/// </summary>
public static class StreakCalculator
{
    public static StreakSummary Calculate(
        IEnumerable<DateTimeOffset> sessionTimestampsUtc,
        TimeZoneInfo? timeZone = null,
        DateOnly? todayOverride = null)
    {
        var tz = timeZone ?? TimeZoneInfo.Local;
        var today = todayOverride ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).DateTime);

        var countsByDate = new Dictionary<DateOnly, int>();
        foreach (var utc in sessionTimestampsUtc)
        {
            var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, tz).DateTime);
            countsByDate[localDate] = countsByDate.TryGetValue(localDate, out var c) ? c + 1 : 1;
        }

        if (countsByDate.Count == 0)
        {
            return new StreakSummary(0, 0, 0, 0);
        }

        int todayBlocks = countsByDate.TryGetValue(today, out var tb) ? tb : 0;

        // Racha actual: cuenta desde hoy si hay sesiones hoy, o desde ayer si aún no entrenó hoy
        int currentStreak = 0;
        var cursor = countsByDate.ContainsKey(today) ? today : today.AddDays(-1);
        while (countsByDate.ContainsKey(cursor))
        {
            currentStreak++;
            cursor = cursor.AddDays(-1);
        }

        // Racha máxima histórica
        var sortedDates = countsByDate.Keys.OrderBy(d => d).ToList();
        int longest = 1;
        int running = 1;
        for (int i = 1; i < sortedDates.Count; i++)
        {
            if (sortedDates[i] == sortedDates[i - 1].AddDays(1))
            {
                running++;
                if (running > longest)
                    longest = running;
            }
            else
            {
                running = 1;
            }
        }

        return new StreakSummary(
            CurrentStreakDays: currentStreak,
            LongestStreakDays: Math.Max(longest, currentStreak),
            BlocksCompletedToday: todayBlocks,
            TotalActiveDays: countsByDate.Count);
    }

    public static IReadOnlyList<DailyActivityPoint> BuildHeatmap(
        IEnumerable<DateTimeOffset> sessionTimestampsUtc,
        int days = 90,
        TimeZoneInfo? timeZone = null,
        DateOnly? todayOverride = null)
    {
        var tz = timeZone ?? TimeZoneInfo.Local;
        var today = todayOverride ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).DateTime);

        var counts = new Dictionary<DateOnly, int>();
        foreach (var utc in sessionTimestampsUtc)
        {
            var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, tz).DateTime);
            counts[localDate] = counts.TryGetValue(localDate, out var c) ? c + 1 : 1;
        }

        var result = new List<DailyActivityPoint>(days);
        var start = today.AddDays(-(days - 1));
        for (int i = 0; i < days; i++)
        {
            var date = start.AddDays(i);
            result.Add(new DailyActivityPoint(date, counts.TryGetValue(date, out var c) ? c : 0));
        }

        return result;
    }
}
