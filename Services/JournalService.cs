using Keepsake.Models.Entities;
using Keepsake.Models.Forms;
using Keepsake.Models.Records;
using Supabase.Postgrest;
using Supabase.Postgrest.Exceptions;

namespace Keepsake.Services;

public sealed class JournalService : IJournalService
{
    private readonly Supabase.Client _supabase;
    private readonly IAuthService _auth;
    private readonly IPhotoService _photos;

    public JournalService(Supabase.Client supabase, IAuthService auth, IPhotoService photos)
    {
        _supabase = supabase;
        _auth = auth;
        _photos = photos;
    }

    public async Task<ServiceResult<PagedResult<JournalCard>>> GetDashboardAsync(int page, int pageSize)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult<PagedResult<JournalCard>>.Fail("Sign in to view your journals.");
        }

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 24);
        var from = (safePage - 1) * safeSize;
        // Fetch one extra row so we know whether a next page exists in a single database request.
        var to = from + safeSize;

        try
        {
            var response = await _supabase
                .From<JournalDashboardRecord>()
                .Order(j => j.LastActivityAt, Constants.Ordering.Descending)
                .Range(from, to)
                .Get();

            var rows = response.Models;
            var hasNext = rows.Count > safeSize;
            var items = rows.Take(safeSize).Select(ToCard).ToList();

            return ServiceResult<PagedResult<JournalCard>>.Ok(new PagedResult<JournalCard>
            {
                Items = items,
                Page = safePage,
                PageSize = safeSize,
                HasNextPage = hasNext
            });
        }
        catch (PostgrestException)
        {
            return ServiceResult<PagedResult<JournalCard>>.Fail("Could not load your journals right now.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<PagedResult<JournalCard>>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult<Journal>> GetByIdAsync(Guid journalId)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult<Journal>.Fail("Sign in to open this journal.");
        }

        try
        {
            var record = await _supabase
                .From<JournalRecord>()
                .Where(j => j.Id == journalId)
                .Single();

            return record is null
                ? ServiceResult<Journal>.Fail("Journal not found.")
                : ServiceResult<Journal>.Ok(ToEntity(record));
        }
        catch (PostgrestException)
        {
            return ServiceResult<Journal>.Fail("Could not load that journal.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<Journal>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult<Journal>> CreateAsync(JournalForm form)
    {
        if (_auth.CurrentUser is not { } user)
        {
            return ServiceResult<Journal>.Fail("Sign in to create a journal.");
        }

        try
        {
            var record = new JournalRecord
            {
                UserId = user.UserId,
                Title = form.Title.Trim(),
                Description = form.Description.Trim()
            };

            var response = await _supabase.From<JournalRecord>().Insert(record);
            var created = response.Models.FirstOrDefault();
            return created is null
                ? ServiceResult<Journal>.Fail("Journal could not be created.")
                : ServiceResult<Journal>.Ok(ToEntity(created), "Journal created.");
        }
        catch (PostgrestException)
        {
            return ServiceResult<Journal>.Fail("Could not save the new journal. Check the title length and try again.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<Journal>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult<Journal>> RenameAsync(Guid journalId, JournalForm form)
    {
        if (_auth.CurrentUser is not { } user)
        {
            return ServiceResult<Journal>.Fail("Sign in to update this journal.");
        }

        try
        {
            var record = new JournalRecord
            {
                Id = journalId,
                UserId = user.UserId,
                Title = form.Title.Trim(),
                Description = form.Description.Trim()
            };

            var response = await _supabase.From<JournalRecord>().Update(record);
            var updated = response.Models.FirstOrDefault();
            return updated is null
                ? ServiceResult<Journal>.Fail("Journal not found.")
                : ServiceResult<Journal>.Ok(ToEntity(updated), "Journal updated.");
        }
        catch (PostgrestException)
        {
            return ServiceResult<Journal>.Fail("Could not update that journal.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<Journal>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult> DeleteAsync(Guid journalId)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult.Fail("Sign in to delete a journal.");
        }

        try
        {
            await _photos.DeleteStorageForJournalAsync(journalId);
            await _supabase
                .From<JournalRecord>()
                .Where(j => j.Id == journalId)
                .Delete();

            return ServiceResult.Ok("Journal deleted.");
        }
        catch (PostgrestException)
        {
            return ServiceResult.Fail("Could not delete that journal.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    private static Journal ToEntity(JournalRecord r) => new()
    {
        Id = r.Id,
        UserId = r.UserId,
        Title = r.Title,
        Description = r.Description,
        CreatedAt = r.CreatedAt,
        UpdatedAt = r.UpdatedAt
    };

    private static JournalCard ToCard(JournalDashboardRecord r) => new()
    {
        Id = r.Id,
        Title = r.Title,
        Description = r.Description,
        EntryCount = r.EntryCount,
        LastEntryAt = r.LastEntryAt,
        LastActivityAt = r.LastActivityAt,
        CurrentStreak = r.CurrentStreak,
        LongestStreak = r.LongestStreak,
        WroteToday = r.WroteToday
    };
}
