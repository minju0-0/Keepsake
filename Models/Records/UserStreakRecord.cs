using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Keepsake.Models.Records;

/// <summary>Read-only single-row projection backed by public.user_streak_summary.</summary>
[Table("user_streak_summary")]
public class UserStreakRecord : BaseModel
{
    [PrimaryKey("user_id", false)]
    public Guid UserId { get; set; }

    [Column("current_streak")]
    public int CurrentStreak { get; set; }

    [Column("longest_streak")]
    public int LongestStreak { get; set; }

    [Column("wrote_today")]
    public bool WroteToday { get; set; }
}
