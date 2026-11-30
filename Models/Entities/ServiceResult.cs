namespace Keepsake.Models.Entities;

public class ServiceResult
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public string? InfoMessage { get; init; }

    public static ServiceResult Ok(string? infoMessage = null) =>
        new() { Success = true, InfoMessage = infoMessage };

    public static ServiceResult Fail(string errorMessage) =>
        new() { Success = false, ErrorMessage = errorMessage };
}

public sealed class ServiceResult<T> : ServiceResult
{
    public T? Data { get; init; }

    public static ServiceResult<T> Ok(T data, string? infoMessage = null) =>
        new() { Success = true, Data = data, InfoMessage = infoMessage };

    public new static ServiceResult<T> Fail(string errorMessage) =>
        new() { Success = false, ErrorMessage = errorMessage };
}
