using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Keepsake.Models.Records;

[Table("entries")]
public class EntryRecord : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("journal_id", ignoreOnUpdate: true)]
    public Guid JournalId { get; set; }

    [Column("user_id", ignoreOnUpdate: true)]
    public Guid UserId { get; set; }

    [Column("title")]
    public string Title { get; set; } = string.Empty;

    [Column("content_html")]
    public string ContentHtml { get; set; } = string.Empty;

    [Column("word_count")]
    public int WordCount { get; set; }

    [Column("created_at", ignoreOnInsert: true, ignoreOnUpdate: true)]
    public DateTimeOffset CreatedAt { get; set; }

    [Column("updated_at", ignoreOnInsert: true, ignoreOnUpdate: true)]
    public DateTimeOffset UpdatedAt { get; set; }

    [Column("deleted_at")]
    public DateTimeOffset? DeletedAt { get; set; }
}
