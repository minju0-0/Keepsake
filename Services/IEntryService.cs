using Keepsake.Models.Entities;
using Keepsake.Models.Forms;

namespace Keepsake.Services;

public interface IEntryService
{
    Task<ServiceResult<PagedResult<Entry>>> GetByJournalAsync(Guid journalId, int page, int pageSize);
    Task<ServiceResult<List<Entry>>> GetAllByJournalAsync(Guid journalId);
    Task<ServiceResult<Entry>> GetByIdAsync(Guid entryId);
    Task<ServiceResult<Entry>> SaveAsync(Guid journalId, Guid? entryId, EntryForm form);
    Task<ServiceResult> SoftDeleteAsync(Guid entryId);
    Task<ServiceResult<PagedResult<Entry>>> GetDeletedAsync(int page, int pageSize);
    Task<ServiceResult> RestoreAsync(Guid entryId);
    Task<ServiceResult> PermanentDeleteAsync(Guid entryId);
}
