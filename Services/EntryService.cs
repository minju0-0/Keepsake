using Keepsake.Common;
using Keepsake.Models.Entities;
using Keepsake.Models.Forms;
using Keepsake.Models.Records;
using Supabase.Postgrest;
using Supabase.Postgrest.Exceptions;

namespace Keepsake.Services;

public sealed class EntryService : IEntryService
{
    private readonly Supabase.Client _supabase;
    private readonly IAuthService _auth;
    private readonly IPhotoService _photos;

    public EntryService(Supabase.Client supabase, IAuthService auth, IPhotoService photos)
    {
        _supabase = supabase;
        _auth = auth;
        _photos = photos;
    }

    public async Task<ServiceResult<PagedResult<Entry>>> GetByJournalAsync(Guid journalId, int page, int pageSize)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult<PagedResult<Entry>>.Fail("Sign in to read entries.");
        }

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 50);
        var from = (safePage - 1) * safeSize;
        var to = from + safeSize;

        try
        {
            var response = await _supabase
                .From<EntryRecord>()
                .Where(e => e.JournalId == journalId && e.DeletedAt == null)
                .Order(e => e.CreatedAt, Constants.Ordering.Descending)
                .Range(from, to)
                .Get();

            var rows = response.Models;
            return ServiceResult<PagedResult<Entry>>.Ok(new PagedResult<Entry>
            {
                Items = rows.Take(safeSize).Select(ToEntity).ToList(),
                Page = safePage,
                PageSize = safeSize,
                HasNextPage = rows.Count > safeSize
            });
        }
        catch (PostgrestException)
        {
            return ServiceResult<PagedResult<Entry>>.Fail("Could not load entries right now.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<PagedResult<Entry>>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult<List<Entry>>> GetAllByJournalAsync(Guid journalId)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult<List<Entry>>.Fail("Sign in to read entries.");
        }

        try
        {
            var response = await _supabase
                .From<EntryRecord>()
                .Where(e => e.JournalId == journalId && e.DeletedAt == null)
                .Order(e => e.CreatedAt, Constants.Ordering.Ascending)
                .Get();

            return ServiceResult<List<Entry>>.Ok(response.Models.Select(ToEntity).ToList());
        }
        catch (PostgrestException)
        {
            return ServiceResult<List<Entry>>.Fail("Could not load journal entries for export.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<List<Entry>>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult<Entry>> GetByIdAsync(Guid entryId)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult<Entry>.Fail("Sign in to view this entry.");
        }

        try
        {
            var record = await _supabase
                .From<EntryRecord>()
                .Where(e => e.Id == entryId && e.DeletedAt == null)
                .Single();

            return record is null
                ? ServiceResult<Entry>.Fail("Entry not found or moved to Recently deleted.")
                : ServiceResult<Entry>.Ok(ToEntity(record));
        }
        catch (PostgrestException)
        {
            return ServiceResult<Entry>.Fail("Could not load that entry.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<Entry>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult<Entry>> SaveAsync(Guid journalId, Guid? entryId, EntryForm form)
    {
        if (_auth.CurrentUser is not { } user)
        {
            return ServiceResult<Entry>.Fail("Sign in to save entries.");
        }

        var cleanHtml = HtmlContentHelper.SanitizeForSave(form.ContentHtml);
        var wordCount = HtmlContentHelper.CountWords(cleanHtml);
        var title = form.Title.Trim();

        try
        {
            if (entryId is null)
            {
                var record = new EntryRecord
                {
                    JournalId = journalId,
                    UserId = user.UserId,
                    Title = title,
                    ContentHtml = cleanHtml,
                    WordCount = wordCount,
                    DeletedAt = null
                };

                var inserted = await _supabase.From<EntryRecord>().Insert(record);
                var created = inserted.Models.FirstOrDefault();
                return created is null
                    ? ServiceResult<Entry>.Fail("Entry could not be created.")
                    : ServiceResult<Entry>.Ok(ToEntity(created), "Entry saved.");
            }

            var updatedResponse = await _supabase
                .From<EntryRecord>()
                .Where(e => e.Id == entryId.Value && e.DeletedAt == null)
                .Set(e => e.Title, title)
                .Set(e => e.ContentHtml, cleanHtml)
                .Set(e => e.WordCount, wordCount)
                .Update();

            var updated = updatedResponse.Models.FirstOrDefault();
            return updated is null
                ? ServiceResult<Entry>.Fail("Entry not found.")
                : ServiceResult<Entry>.Ok(ToEntity(updated), "Entry saved.");
        }
        catch (PostgrestException)
        {
            return ServiceResult<Entry>.Fail("Could not save the entry. Check title and length limits.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<Entry>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult> SoftDeleteAsync(Guid entryId)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult.Fail("Sign in to remove entries.");
        }

        try
        {
            var response = await _supabase
                .From<EntryRecord>()
                .Where(e => e.Id == entryId && e.DeletedAt == null)
                .Set(e => e.DeletedAt!, DateTimeOffset.UtcNow)
                .Update();

            return response.Models.Count == 0
                ? ServiceResult.Fail("Entry not found.")
                : ServiceResult.Ok("Moved to Recently deleted.");
        }
        catch (PostgrestException)
        {
            return ServiceResult.Fail("Could not move that entry to Recently deleted.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult<PagedResult<Entry>>> GetDeletedAsync(int page, int pageSize)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult<PagedResult<Entry>>.Fail("Sign in to view deleted entries.");
        }

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 50);
        var from = (safePage - 1) * safeSize;
        var to = from + safeSize;

        try
        {
            var response = await _supabase
                .From<EntryRecord>()
                .Where(e => e.DeletedAt != null)
                .Order(e => e.DeletedAt!, Constants.Ordering.Descending)
                .Range(from, to)
                .Get();

            var rows = response.Models;
            return ServiceResult<PagedResult<Entry>>.Ok(new PagedResult<Entry>
            {
                Items = rows.Take(safeSize).Select(ToEntity).ToList(),
                Page = safePage,
                PageSize = safeSize,
                HasNextPage = rows.Count > safeSize
            });
        }
        catch (PostgrestException)
        {
            return ServiceResult<PagedResult<Entry>>.Fail("Could not load Recently deleted entries.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<PagedResult<Entry>>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult> RestoreAsync(Guid entryId)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult.Fail("Sign in to restore entries.");
        }

        try
        {
            var response = await _supabase
                .From<EntryRecord>()
                .Where(e => e.Id == entryId && e.DeletedAt != null)
                .Set(e => e.DeletedAt!, null)
                .Update();

            return response.Models.Count == 0
                ? ServiceResult.Fail("Deleted entry not found.")
                : ServiceResult.Ok("Entry restored.");
        }
        catch (PostgrestException)
        {
            return ServiceResult.Fail("Could not restore that entry.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult> PermanentDeleteAsync(Guid entryId)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult.Fail("Sign in to delete entries.");
        }

        try
        {
            await _photos.DeleteStorageForEntryAsync(entryId);
            await _supabase
                .From<EntryRecord>()
                .Where(e => e.Id == entryId)
                .Delete();

            return ServiceResult.Ok("Entry permanently deleted.");
        }
        catch (PostgrestException)
        {
            return ServiceResult.Fail("Could not permanently delete that entry.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    private static Entry ToEntity(EntryRecord r) => new()
    {
        Id = r.Id,
        JournalId = r.JournalId,
        UserId = r.UserId,
        Title = r.Title,
        ContentHtml = HtmlContentHelper.SanitizeForRender(r.ContentHtml),
        WordCount = r.WordCount,
        CreatedAt = r.CreatedAt,
        UpdatedAt = r.UpdatedAt,
        DeletedAt = r.DeletedAt
    };
}
