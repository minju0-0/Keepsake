using Keepsake.Models.Entities;

namespace Keepsake.Services;

public interface IExportService
{
    Task<ServiceResult<ExportFile>> ExportEntryPdfAsync(Guid entryId);
    Task<ServiceResult<ExportFile>> ExportEntryDocxAsync(Guid entryId);
    Task<ServiceResult<ExportFile>> ExportJournalPdfAsync(Guid journalId);
    Task<ServiceResult<ExportFile>> ExportJournalDocxAsync(Guid journalId);
}
