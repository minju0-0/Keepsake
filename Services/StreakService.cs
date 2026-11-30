using Keepsake.Models.Entities;
using Keepsake.Models.Records;
using Supabase.Postgrest.Exceptions;

namespace Keepsake.Services;

public sealed class StreakService : IStreakService
{
    private readonly Supabase.Client _supabase;
    private readonly IAuthService _auth;

    public StreakService(Supabase.Client supabase, IAuthService auth)
    {
        _supabase = supabase;
        _auth = auth;
    }

    public async Task<ServiceResult<StreakSummary>> GetSummaryAsync()
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult<StreakSummary>.Fail("Sign in to view your streak.");
        }

        try
        {
            var record = await _supabase
                .From<UserStreakRecord>()
                .Single();

            return ServiceResult<StreakSummary>.Ok(record is null
                ? new StreakSummary()
                : new StreakSummary
                {
                    CurrentStreak = record.CurrentStreak,
                    LongestStreak = record.LongestStreak,
                    WroteToday = record.WroteToday
                });
        }
        catch (PostgrestException)
        {
            return ServiceResult<StreakSummary>.Fail("Could not load your streak summary.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<StreakSummary>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }
}
