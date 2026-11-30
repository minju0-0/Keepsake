namespace Keepsake.Models.Entities;

public sealed class EntryPhoto
{
    public Guid Id { get; init; }
    public Guid EntryId { get; init; }
    public string StoragePath { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string ContentType { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public string Caption { get; init; } = string.Empty;
    public string SignedUrl { get; init; } = string.Empty;
    public DateTimeOffset CreatedAt { get; init; }
}
