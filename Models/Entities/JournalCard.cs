namespace Keepsake.Models.Entities;

public sealed class JournalCard
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int EntryCount { get; init; }
    public DateTimeOffset? LastEntryAt { get; init; }
    public DateTimeOffset LastActivityAt { get; init; }
    public int CurrentStreak { get; init; }
    public int LongestStreak { get; init; }
    public bool WroteToday { get; init; }
}
