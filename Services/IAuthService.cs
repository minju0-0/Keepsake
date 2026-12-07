using Keepsake.Models.Entities;
using Keepsake.Models.Forms;

namespace Keepsake.Services;

public interface IAuthService
{
    event Action? Changed;
    UserSession? CurrentUser { get; }
    Task<bool> EnsureInitializedAsync();
    Task<ServiceResult> SignUpAsync(SignUpForm form);
    Task<ServiceResult> SignInAsync(SignInForm form);
    Task<ServiceResult> SendPasswordResetAsync(ForgotPasswordForm form, string redirectUrl);
    Task<ServiceResult> CompleteRecoverySessionAsync(string? accessToken, string? refreshToken);
    Task<ServiceResult> UpdatePasswordAsync(string newPassword);
    Task SignOutAsync();
}
