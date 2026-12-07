using System.Text.Json;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Keepsake.Models.Entities;
using Keepsake.Models.Forms;
using Supabase.Gotrue;
using Supabase.Gotrue.Exceptions;
using Supabase.Gotrue.Interfaces;
using static Supabase.Gotrue.Constants;

namespace Keepsake.Services;

/// <summary>
/// Manages per-circuit Supabase Auth state (username + password) and encrypted session persistence.
/// </summary>
public sealed class AuthService : IAuthService, IDisposable
{
    private const string SessionStorageKey = "keepsake.supabase_session";
    private const string AuthEmailDomain = "keepsake.app";

    private readonly Supabase.Client _supabase;
    private readonly ProtectedLocalStorage _localStorage;
    private readonly SupabaseAuthStateProvider _authStateProvider;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    private bool _initialized;
    private bool _disposed;

    public event Action? Changed;

    public AuthService(
        Supabase.Client supabase,
        ProtectedLocalStorage localStorage,
        SupabaseAuthStateProvider authStateProvider)
    {
        _supabase = supabase;
        _localStorage = localStorage;
        _authStateProvider = authStateProvider;
        _supabase.Auth.AddStateChangedListener(OnSupabaseAuthStateChanged);
    }

    public UserSession? CurrentUser
    {
        get
        {
            var user = _supabase.Auth.CurrentUser;
            if (user is null || !Guid.TryParse(user.Id, out var userId))
            {
                return null;
            }

            return new UserSession
            {
                UserId = userId,
                Username = ResolveDisplayUsername(user)
            };
        }
    }

    public async Task<bool> EnsureInitializedAsync()
    {
        if (_initialized) return CurrentUser is not null;

        await _initLock.WaitAsync();
        try
        {
            if (_initialized) return CurrentUser is not null;

            var stored = await _localStorage.GetAsync<StoredSession>(SessionStorageKey);
            if (stored.Success && stored.Value is not null
                && !string.IsNullOrWhiteSpace(stored.Value.AccessToken)
                && !string.IsNullOrWhiteSpace(stored.Value.RefreshToken))
            {
                try
                {
                    await _supabase.Auth.SetSession(stored.Value.AccessToken, stored.Value.RefreshToken);
                    await PersistCurrentSessionAsync();
                }
                catch
                {
                    await ClearStoredSessionAsync();
                }
            }

            _initialized = true;
            _authStateProvider.NotifyStateChanged();
            Changed?.Invoke();
            return CurrentUser is not null;
        }
        catch
        {
            _initialized = true;
            return false;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task<ServiceResult> SignUpAsync(SignUpForm form)
    {
        try
        {
            var username = form.Username.Trim();
            var authEmail = form.Email.Trim().ToLowerInvariant();
            var (rpcAvailable, existingEmail) = await ResolveAuthEmailForUsernameAsync(username);
            if (!rpcAvailable)
            {
                return ServiceResult.Fail(
                    "Database setup update required: run the latest database/schema.sql in your Supabase SQL Editor so username sign-in can look up your email.");
            }

            if (!string.IsNullOrWhiteSpace(existingEmail))
            {
                return ServiceResult.Fail("That username is already taken. Try signing in instead.");
            }

            var options = new SignUpOptions
            {
                Data = new Dictionary<string, object> { ["username"] = username }
            };

            var result = await _supabase.Auth.SignUpAsync(SignUpType.Email, authEmail, form.Password, options);

            // Supabase returns an obfuscated user with empty Identities when the identifier already exists.
            if (result.User?.Identities is { Count: 0 })
            {
                return ServiceResult.Fail("An account with that email already exists. Try signing in instead.");
            }

            if (result.Session is not null)
            {
                _initialized = true;
                await PersistSessionAsync(result.Session);
                _authStateProvider.NotifyStateChanged();
                Changed?.Invoke();
                return ServiceResult.Ok("Account created. Welcome to Keepsake.");
            }

            return ServiceResult.Fail(
                "Account created, but Supabase did not start a session because 'Confirm email' is enabled. " +
                "Disable Authentication -> Sign In / Providers -> Email -> Confirm email in your Supabase dashboard, then sign in.");
        }
        catch (GotrueException ex)
        {
            return ServiceResult.Fail(MapAuthError(ex, "Could not create your account."));
        }
        catch (HttpRequestException)
        {
            return ServiceResult.Fail("Unable to reach Supabase right now. Check your internet connection and try again.");
        }
    }

    public async Task<ServiceResult> SignInAsync(SignInForm form)
    {
        try
        {
            var (_, resolvedEmail) = await ResolveAuthEmailForUsernameAsync(form.Username);
            var authEmail = !string.IsNullOrWhiteSpace(resolvedEmail) ? resolvedEmail : ToSupabaseEmail(form.Username);
            var session = await _supabase.Auth.SignInWithPassword(authEmail, form.Password);
            if (session is null || string.IsNullOrWhiteSpace(session.AccessToken))
            {
                return ServiceResult.Fail("Sign-in did not return an active session. Please try again.");
            }

            _initialized = true;
            await PersistSessionAsync(session);
            _authStateProvider.NotifyStateChanged();
            Changed?.Invoke();
            return ServiceResult.Ok();
        }
        catch (GotrueException ex)
        {
            return ServiceResult.Fail(MapAuthError(ex, "Incorrect username or password."));
        }
        catch (HttpRequestException)
        {
            return ServiceResult.Fail("Unable to reach Supabase right now. Check your internet connection and try again.");
        }
    }

    public async Task<ServiceResult> SendPasswordResetAsync(ForgotPasswordForm form, string redirectUrl)
    {
        try
        {
            var identifier = form.Identifier.Trim();
            string? targetEmail;

            if (identifier.Contains('@'))
            {
                targetEmail = identifier.ToLowerInvariant();
            }
            else
            {
                var (rpcAvailable, resolvedEmail) = await ResolveAuthEmailForUsernameAsync(identifier);
                if (!rpcAvailable)
                {
                    return ServiceResult.Fail(
                        "Database setup update required: run the latest database/schema.sql in your Supabase SQL Editor.");
                }

                targetEmail = resolvedEmail;
            }

            if (string.IsNullOrWhiteSpace(targetEmail))
            {
                return ServiceResult.Ok(
                    "If an account matches that username or email, a password reset link has been sent.");
            }

            if (targetEmail.EndsWith($"@{AuthEmailDomain}", StringComparison.OrdinalIgnoreCase))
            {
                return ServiceResult.Fail(
                    "This account uses a legacy username without a real email address on file, so a reset email cannot be sent.");
            }

            var options = new ResetPasswordForEmailOptions(targetEmail)
            {
                RedirectTo = redirectUrl,
                FlowType = OAuthFlowType.Implicit
            };

            await _supabase.Auth.ResetPasswordForEmail(options);
            return ServiceResult.Ok(
                "If an account matches that username or email, a password reset link has been sent. Check your inbox and spam folder.");
        }
        catch (GotrueException ex)
        {
            return ServiceResult.Fail(MapAuthError(ex, "Could not send a password reset email right now."));
        }
        catch (HttpRequestException)
        {
            return ServiceResult.Fail("Unable to reach Supabase right now. Check your internet connection and try again.");
        }
    }

    public async Task<ServiceResult> CompleteRecoverySessionAsync(string? accessToken, string? refreshToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(refreshToken))
        {
            return ServiceResult.Fail("This password reset link is missing or has expired.");
        }

        try
        {
            var session = await _supabase.Auth.SetSession(accessToken, refreshToken);
            if (session is null || string.IsNullOrWhiteSpace(session.AccessToken))
            {
                return ServiceResult.Fail("This password reset link is invalid or has expired.");
            }

            _initialized = true;
            await PersistSessionAsync(session);
            _authStateProvider.NotifyStateChanged();
            Changed?.Invoke();
            return ServiceResult.Ok();
        }
        catch (GotrueException ex)
        {
            return ServiceResult.Fail(MapAuthError(ex, "This password reset link is invalid or has expired."));
        }
        catch (HttpRequestException)
        {
            return ServiceResult.Fail("Unable to reach Supabase right now. Check your internet connection and try again.");
        }
    }

    public async Task<ServiceResult> UpdatePasswordAsync(string newPassword)
    {
        if (_supabase.Auth.CurrentSession is null)
        {
            return ServiceResult.Fail("Your recovery session has expired. Request a new reset link.");
        }

        try
        {
            await _supabase.Auth.Update(new UserAttributes { Password = newPassword });
            await PersistCurrentSessionAsync();
            _authStateProvider.NotifyStateChanged();
            Changed?.Invoke();
            return ServiceResult.Ok("Password updated. Redirecting to your notebooks...");
        }
        catch (GotrueException ex)
        {
            return ServiceResult.Fail(MapAuthError(ex, "Could not update your password. Try requesting a new reset link."));
        }
        catch (HttpRequestException)
        {
            return ServiceResult.Fail("Unable to reach Supabase right now. Check your internet connection and try again.");
        }
    }

    public async Task SignOutAsync()
    {
        try
        {
            await _supabase.Auth.SignOut();
        }
        catch
        {
            try { await _supabase.Auth.SignOut(SignOutScope.Local); } catch { /* ignore */ }
        }

        await ClearStoredSessionAsync();
        _authStateProvider.NotifyStateChanged();
        Changed?.Invoke();
    }

    internal static string ResolveDisplayUsername(User user)
    {
        if (user.UserMetadata is not null
            && user.UserMetadata.TryGetValue("username", out var raw)
            && !string.IsNullOrWhiteSpace(raw?.ToString()))
        {
            return raw.ToString()!;
        }

        var email = user.Email ?? string.Empty;
        var at = email.IndexOf('@');
        return at > 0 ? email[..at] : (string.IsNullOrWhiteSpace(email) ? "user" : email);
    }

    // Supabase Auth requires an email identifier underneath; map normalized usernames to a synthetic domain as legacy fallback.
    private static string ToSupabaseEmail(string username) =>
        $"{username.Trim().ToLowerInvariant()}@{AuthEmailDomain}";

    private async Task<(bool Available, string? Email)> ResolveAuthEmailForUsernameAsync(string username)
    {
        try
        {
            var response = await _supabase.Rpc(
                "get_email_for_username",
                new Dictionary<string, object> { ["p_username"] = username.Trim() });

            if (response.ResponseMessage is { IsSuccessStatusCode: false })
            {
                return (false, null);
            }

            if (string.IsNullOrWhiteSpace(response.Content) || response.Content == "null")
            {
                return (true, null);
            }

            var email = JsonSerializer.Deserialize<string?>(response.Content);
            return (true, string.IsNullOrWhiteSpace(email) ? null : email.Trim());
        }
        catch (Supabase.Postgrest.Exceptions.PostgrestException)
        {
            return (false, null);
        }
    }

    private void OnSupabaseAuthStateChanged(IGotrueClient<User, Session> sender, AuthState state)
    {
        if (_disposed) return;

        if (state is AuthState.TokenRefreshed or AuthState.SignedOut)
        {
            _ = HandleBackgroundAuthChangeAsync(state);
        }
    }

    private async Task HandleBackgroundAuthChangeAsync(AuthState state)
    {
        try
        {
            if (state == AuthState.TokenRefreshed)
            {
                await PersistCurrentSessionAsync();
            }
            else if (state == AuthState.SignedOut)
            {
                await ClearStoredSessionAsync();
            }

            _authStateProvider.NotifyStateChanged();
            Changed?.Invoke();
        }
        catch
        {
            // Circuit may have disconnected before the background refresh callback finished.
        }
    }

    private Task PersistCurrentSessionAsync()
    {
        var session = _supabase.Auth.CurrentSession;
        return session is null ? Task.CompletedTask : PersistSessionAsync(session);
    }

    private async Task PersistSessionAsync(Session session)
    {
        if (string.IsNullOrWhiteSpace(session.AccessToken) || string.IsNullOrWhiteSpace(session.RefreshToken))
        {
            return;
        }

        await _localStorage.SetAsync(SessionStorageKey, new StoredSession(session.AccessToken, session.RefreshToken));
    }

    private async Task ClearStoredSessionAsync()
    {
        try { await _localStorage.DeleteAsync(SessionStorageKey); } catch { /* ignore */ }
    }

    private static string MapAuthError(GotrueException ex, string fallback) => ex.ErrorCode switch
    {
        "invalid_credentials" => "Incorrect username or password.",
        "email_not_confirmed" => "Supabase blocked sign-in because 'Confirm email' is still enabled in your Supabase project. Turn off Authentication -> Sign In / Providers -> Email -> Confirm email, or confirm this user in Supabase Auth -> Users.",
        "user_already_exists" or "email_exists" => "An account with that email or username already exists.",
        "weak_password" => "Please choose a stronger password (at least 8 characters).",
        "over_email_send_rate_limit" or "over_request_rate_limit" => "Too many attempts. Wait a moment and try again.",
        _ => ex.Reason switch
        {
            FailureHint.Reason.Offline => "Unable to reach Supabase right now. Check your connection.",
            FailureHint.Reason.UserEmailNotConfirmed => "Supabase blocked sign-in because 'Confirm email' is still enabled in your Supabase project. Turn off Authentication -> Sign In / Providers -> Email -> Confirm email.",
            FailureHint.Reason.UserAlreadyRegistered => "An account with that email or username already exists.",
            FailureHint.Reason.UserBadLogin => "Incorrect username or password.",
            _ => fallback
        }
    };

    public void Dispose()
    {
        _disposed = true;
        _supabase.Auth.RemoveStateChangedListener(OnSupabaseAuthStateChanged);
        _initLock.Dispose();
    }

    private sealed record StoredSession(string AccessToken, string RefreshToken);
}
