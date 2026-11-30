namespace Keepsake.Models.Entities;

public sealed class UserSession
{
    public Guid UserId { get; init; }
    public string Username { get; init; } = string.Empty;
}
