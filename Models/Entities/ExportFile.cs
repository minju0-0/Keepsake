namespace Keepsake.Models.Entities;

public sealed class ExportFile
{
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public required byte[] Bytes { get; init; }
}
