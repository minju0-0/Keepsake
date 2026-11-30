using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace Keepsake.Services;

/// <summary>
/// Exposes the circuit-scoped Supabase user as Blazor's cascading AuthenticationState.
/// </summary>
public sealed class SupabaseAuthStateProvider : AuthenticationStateProvider
{
    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());
    private readonly Supabase.Client _supabase;

    public SupabaseAuthStateProvider(Supabase.Client supabase)
    {
        _supabase = supabase;
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var user = _supabase.Auth.CurrentUser;
        var session = _supabase.Auth.CurrentSession;

        if (user is null || session is null || string.IsNullOrWhiteSpace(session.AccessToken) || string.IsNullOrWhiteSpace(user.Id))
        {
            return Task.FromResult(new AuthenticationState(Anonymous));
        }

        var username = AuthService.ResolveDisplayUsername(user);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, username)
        };

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "SupabaseAuth"));
        return Task.FromResult(new AuthenticationState(principal));
    }

    public void NotifyStateChanged()
    {
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }
}
