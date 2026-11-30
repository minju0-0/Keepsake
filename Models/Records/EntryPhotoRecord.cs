using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Keepsake.Models.Records;

[Table("entry_photos")]
public class EntryPhotoRecord : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("entry_id", ignoreOnUpdate: true)]
    public Guid EntryId { get; set; }

    [Column("user_id", ignoreOnUpdate: true)]
    public Guid UserId { get; set; }

    [Column("storage_path")]
    public string StoragePath { get; set; } = string.Empty;

    [Column("file_name")]
    public string FileName { get; set; } = string.Empty;

    [Column("content_type")]
    public string ContentType { get; set; } = string.Empty;

    [Column("size_bytes")]
    public long SizeBytes { get; set; }

    [Column("caption")]
    public string Caption { get; set; } = string.Empty;

    [Column("created_at", ignoreOnInsert: true, ignoreOnUpdate: true)]
    public DateTimeOffset CreatedAt { get; set; }
}
