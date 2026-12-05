using System.ComponentModel.DataAnnotations;

namespace Keepsake.Models.Forms;

public class SignUpForm
{
    [Required(ErrorMessage = "Choose a username.")]
    [StringLength(32, MinimumLength = 3, ErrorMessage = "Username must be 3 to 32 characters.")]
    [RegularExpression(@"^[a-zA-Z0-9_-]+$", ErrorMessage = "Use letters, numbers, underscores, or hyphens only.")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter your email address.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(254, ErrorMessage = "Email must be 254 characters or fewer.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Choose a password.")]
    [MinLength(8, ErrorMessage = "Use at least 8 characters for your password.")]
    [StringLength(72, ErrorMessage = "Password must be 72 characters or fewer.")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm your password.")]
    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
