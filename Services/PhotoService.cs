using Microsoft.AspNetCore.Components.Forms;
using Keepsake.Models.Entities;
using Keepsake.Models.Records;
using Supabase.Postgrest;
using Supabase.Postgrest.Exceptions;
using Supabase.Storage.Exceptions;

namespace Keepsake.Services;

public sealed class PhotoService : IPhotoService
{
    public const string BucketName = "journal-photos";
    public const long MaxPhotoBytes = 5 * 1024 * 1024;
    private const int SignedUrlTtlSeconds = 3600;

    private static readonly Dictionary<string, string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp"
    };

    private readonly Supabase.Client _supabase;
    private readonly IAuthService _auth;

    public PhotoService(Supabase.Client supabase, IAuthService auth)
    {
        _supabase = supabase;
        _auth = auth;
    }

    public async Task<ServiceResult<List<EntryPhoto>>> GetForEntryAsync(Guid entryId)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult<List<EntryPhoto>>.Fail("Sign in to view photos.");
        }

        try
        {
            var response = await _supabase
                .From<EntryPhotoRecord>()
                .Where(p => p.EntryId == entryId)
                .Order(p => p.CreatedAt, Constants.Ordering.Ascending)
                .Get();

            var photos = await AttachSignedUrlsAsync(response.Models);
            return ServiceResult<List<EntryPhoto>>.Ok(photos);
        }
        catch (PostgrestException)
        {
            return ServiceResult<List<EntryPhoto>>.Fail("Could not load entry photos.");
        }
        catch (SupabaseStorageException)
        {
            return ServiceResult<List<EntryPhoto>>.Fail("Could not sign private photo links.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<List<EntryPhoto>>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult<Dictionary<Guid, List<EntryPhoto>>>> GetForEntriesAsync(IReadOnlyCollection<Guid> entryIds)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult<Dictionary<Guid, List<EntryPhoto>>>.Fail("Sign in to load photos.");
        }

        if (entryIds.Count == 0)
        {
            return ServiceResult<Dictionary<Guid, List<EntryPhoto>>>.Ok(new Dictionary<Guid, List<EntryPhoto>>());
        }

        try
        {
            var idStrings = entryIds.Select(id => id.ToString()).ToList();
            var response = await _supabase
                .From<EntryPhotoRecord>()
                .Filter("entry_id", Constants.Operator.In, idStrings)
                .Order(p => p.CreatedAt, Constants.Ordering.Ascending)
                .Get();

            var grouped = response.Models
                .GroupBy(r => r.EntryId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(r => ToEntity(r, string.Empty)).ToList());

            return ServiceResult<Dictionary<Guid, List<EntryPhoto>>>.Ok(grouped);
        }
        catch (PostgrestException)
        {
            return ServiceResult<Dictionary<Guid, List<EntryPhoto>>>.Fail("Could not load journal photos.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<Dictionary<Guid, List<EntryPhoto>>>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult<EntryPhoto>> UploadAsync(Guid entryId, IBrowserFile file, string caption)
    {
        if (_auth.CurrentUser is not { } user)
        {
            return ServiceResult<EntryPhoto>.Fail("Sign in to upload photos.");
        }

        if (!AllowedExtensions.TryGetValue(file.ContentType, out var extension))
        {
            return ServiceResult<EntryPhoto>.Fail("Only JPEG, PNG, and WebP images are supported.");
        }

        if (file.Size <= 0 || file.Size > MaxPhotoBytes)
        {
            return ServiceResult<EntryPhoto>.Fail("Choose a photo under 5 MB.");
        }

        byte[] bytes;
        try
        {
            await using var stream = file.OpenReadStream(MaxPhotoBytes);
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            bytes = memory.ToArray();
        }
        catch (IOException)
        {
            return ServiceResult<EntryPhoto>.Fail("Photo must be 5 MB or smaller.");
        }

        if (!HasValidImageSignature(bytes, file.ContentType))
        {
            return ServiceResult<EntryPhoto>.Fail("The selected file does not match a valid JPEG, PNG, or WebP image.");
        }

        var photoId = Guid.NewGuid();
        var storagePath = $"{user.UserId}/{entryId}/{photoId}{extension}";
        var safeFileName = Path.GetFileName(file.Name);
        if (safeFileName.Length > 180) safeFileName = safeFileName[..180];

        var safeCaption = (caption ?? string.Empty).Trim();
        if (safeCaption.Length > 160) safeCaption = safeCaption[..160];

        try
        {
            var storage = _supabase.Storage.From(BucketName);
            await storage.Upload(bytes, storagePath, new Supabase.Storage.FileOptions
            {
                ContentType = file.ContentType,
                Upsert = false
            });

            try
            {
                var record = new EntryPhotoRecord
                {
                    EntryId = entryId,
                    UserId = user.UserId,
                    StoragePath = storagePath,
                    FileName = safeFileName,
                    ContentType = file.ContentType,
                    SizeBytes = bytes.LongLength,
                    Caption = safeCaption
                };

                var inserted = await _supabase.From<EntryPhotoRecord>().Insert(record);
                var created = inserted.Models.FirstOrDefault();
                if (created is null)
                {
                    await TryRemoveStoragePathsAsync([storagePath]);
                    return ServiceResult<EntryPhoto>.Fail("Could not record the uploaded photo.");
                }

                var signedUrl = await storage.CreateSignedUrl(storagePath, SignedUrlTtlSeconds);
                return ServiceResult<EntryPhoto>.Ok(ToEntity(created, signedUrl), "Photo attached.");
            }
            catch
            {
                await TryRemoveStoragePathsAsync([storagePath]);
                throw;
            }
        }
        catch (SupabaseStorageException)
        {
            return ServiceResult<EntryPhoto>.Fail("Photo upload was rejected by storage permissions.");
        }
        catch (PostgrestException)
        {
            return ServiceResult<EntryPhoto>.Fail("Could not save photo metadata.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<EntryPhoto>.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task<ServiceResult> DeleteAsync(EntryPhoto photo)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult.Fail("Sign in to remove photos.");
        }

        try
        {
            await _supabase.Storage.From(BucketName).Remove(photo.StoragePath);
            await _supabase.From<EntryPhotoRecord>().Where(p => p.Id == photo.Id).Delete();
            return ServiceResult.Ok("Photo removed.");
        }
        catch (SupabaseStorageException)
        {
            return ServiceResult.Fail("Could not delete photo from private storage.");
        }
        catch (PostgrestException)
        {
            return ServiceResult.Fail("Could not delete photo record.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult.Fail("Unable to reach Supabase. Check your internet connection.");
        }
    }

    public async Task DeleteStorageForEntryAsync(Guid entryId)
    {
        try
        {
            var response = await _supabase
                .From<EntryPhotoRecord>()
                .Where(p => p.EntryId == entryId)
                .Get();

            var paths = response.Models.Select(p => p.StoragePath).ToList();
            await TryRemoveStoragePathsAsync(paths);
        }
        catch
        {
            // Best-effort storage cleanup before entry cascade deletion.
        }
    }

    public async Task DeleteStorageForJournalAsync(Guid journalId)
    {
        try
        {
            var entriesResponse = await _supabase
                .From<EntryRecord>()
                .Where(e => e.JournalId == journalId)
                .Get();

            var entryIds = entriesResponse.Models.Select(e => e.Id.ToString()).ToList();
            if (entryIds.Count == 0) return;

            var photosResponse = await _supabase
                .From<EntryPhotoRecord>()
                .Filter("entry_id", Constants.Operator.In, entryIds)
                .Get();

            var paths = photosResponse.Models.Select(p => p.StoragePath).ToList();
            await TryRemoveStoragePathsAsync(paths);
        }
        catch
        {
            // Best-effort storage cleanup before journal cascade deletion.
        }
    }

    public async Task<ServiceResult<byte[]>> DownloadBytesAsync(string storagePath)
    {
        if (_auth.CurrentUser is null)
        {
            return ServiceResult<byte[]>.Fail("Sign in to download photos.");
        }

        try
        {
            var bytes = await _supabase.Storage.From(BucketName).Download(storagePath, (EventHandler<float>?)null);
            return ServiceResult<byte[]>.Ok(bytes);
        }
        catch (SupabaseStorageException)
        {
            return ServiceResult<byte[]>.Fail("Could not download an attached photo.");
        }
        catch (HttpRequestException)
        {
            return ServiceResult<byte[]>.Fail("Unable to reach Supabase while downloading photos.");
        }
    }

    private async Task<List<EntryPhoto>> AttachSignedUrlsAsync(List<EntryPhotoRecord> records)
    {
        if (records.Count == 0) return [];

        var paths = records.Select(r => r.StoragePath).ToList();
        var signed = await _supabase.Storage.From(BucketName).CreateSignedUrls(paths, SignedUrlTtlSeconds);
        var urlByPath = (signed ?? [])
            .Where(s => !string.IsNullOrEmpty(s.Path) && !string.IsNullOrEmpty(s.SignedUrl))
            .ToDictionary(s => s.Path!, s => s.SignedUrl!);

        return records
            .Select(r => ToEntity(r, urlByPath.GetValueOrDefault(r.StoragePath, string.Empty)))
            .ToList();
    }

    private async Task TryRemoveStoragePathsAsync(List<string> paths)
    {
        if (paths.Count == 0) return;
        try { await _supabase.Storage.From(BucketName).Remove(paths); } catch { /* ignore */ }
    }

    private static bool HasValidImageSignature(byte[] bytes, string contentType) => contentType.ToLowerInvariant() switch
    {
        "image/jpeg" => bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
        "image/png" => bytes.Length >= 8
            && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A,
        "image/webp" => bytes.Length >= 12
            && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F'
            && bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P',
        _ => false
    };

    private static EntryPhoto ToEntity(EntryPhotoRecord r, string signedUrl) => new()
    {
        Id = r.Id,
        EntryId = r.EntryId,
        StoragePath = r.StoragePath,
        FileName = r.FileName,
        ContentType = r.ContentType,
        SizeBytes = r.SizeBytes,
        Caption = r.Caption,
        SignedUrl = signedUrl,
        CreatedAt = r.CreatedAt
    };
}
