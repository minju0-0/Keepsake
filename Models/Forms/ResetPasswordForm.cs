using System.ComponentModel.DataAnnotations;

namespace Keepsake.Models.Forms;

public class ResetPasswordForm
{
    [Required(ErrorMessage = "Choose a new password.")]
    [MinLength(8, ErrorMessage = "Use at least 8 characters for your password.")]
    [StringLength(72, ErrorMessage = "Password must be 72 characters or fewer.")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm your new password.")]
    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
