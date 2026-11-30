using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Keepsake.Models.Records;

/// <summary>Read-only projection backed by the public.journal_dashboard SQL view.</summary>
[Table("journal_dashboard")]
public class JournalDashboardRecord : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("user_id")]
    public Guid UserId { get; set; }

    [Column("title")]
    public string Title { get; set; } = string.Empty;

    [Column("description")]
    public string Description { get; set; } = string.Empty;

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; }

    [Column("updated_at")]
    public DateTimeOffset UpdatedAt { get; set; }

    [Column("entry_count")]
    public int EntryCount { get; set; }

    [Column("last_entry_at")]
    public DateTimeOffset? LastEntryAt { get; set; }

    [Column("last_activity_at")]
    public DateTimeOffset LastActivityAt { get; set; }

    [Column("current_streak")]
    public int CurrentStreak { get; set; }

    [Column("longest_streak")]
    public int LongestStreak { get; set; }

    [Column("wrote_today")]
    public bool WroteToday { get; set; }
}
