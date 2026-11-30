using System.ComponentModel.DataAnnotations;

namespace Keepsake.Models.Forms;

public class SignInForm
{
    [Required(ErrorMessage = "Enter your username.")]
    [StringLength(32, MinimumLength = 3, ErrorMessage = "Username must be 3 to 32 characters.")]
    [RegularExpression(@"^[a-zA-Z0-9_-]+$", ErrorMessage = "Use letters, numbers, underscores, or hyphens only.")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter your password.")]
    public string Password { get; set; } = string.Empty;
}
