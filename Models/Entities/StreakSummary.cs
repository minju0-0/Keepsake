namespace Keepsake.Models.Entities;

public sealed class StreakSummary
{
    public int CurrentStreak { get; init; }
    public int LongestStreak { get; init; }
    public bool WroteToday { get; init; }
}
