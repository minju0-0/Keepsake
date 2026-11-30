using Keepsake.Models.Entities;
using Keepsake.Models.Forms;

namespace Keepsake.Services;

public interface IJournalService
{
    Task<ServiceResult<PagedResult<JournalCard>>> GetDashboardAsync(int page, int pageSize);
    Task<ServiceResult<Journal>> GetByIdAsync(Guid journalId);
    Task<ServiceResult<Journal>> CreateAsync(JournalForm form);
    Task<ServiceResult<Journal>> RenameAsync(Guid journalId, JournalForm form);
    Task<ServiceResult> DeleteAsync(Guid journalId);
}
