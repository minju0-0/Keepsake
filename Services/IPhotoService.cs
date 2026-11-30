using Microsoft.AspNetCore.Components.Forms;
using Keepsake.Models.Entities;

namespace Keepsake.Services;

public interface IPhotoService
{
    Task<ServiceResult<List<EntryPhoto>>> GetForEntryAsync(Guid entryId);
    Task<ServiceResult<Dictionary<Guid, List<EntryPhoto>>>> GetForEntriesAsync(IReadOnlyCollection<Guid> entryIds);
    Task<ServiceResult<EntryPhoto>> UploadAsync(Guid entryId, IBrowserFile file, string caption);
    Task<ServiceResult> DeleteAsync(EntryPhoto photo);
    Task DeleteStorageForEntryAsync(Guid entryId);
    Task DeleteStorageForJournalAsync(Guid journalId);
    Task<ServiceResult<byte[]>> DownloadBytesAsync(string storagePath);
}
