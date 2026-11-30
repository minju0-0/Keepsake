using Keepsake.Models.Entities;

namespace Keepsake.Services;

public interface IStreakService
{
    Task<ServiceResult<StreakSummary>> GetSummaryAsync();
}
