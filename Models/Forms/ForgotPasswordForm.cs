using System.ComponentModel.DataAnnotations;

namespace Keepsake.Models.Forms;

public class ForgotPasswordForm
{
    [Required(ErrorMessage = "Enter your username or email.")]
    [StringLength(254, ErrorMessage = "Must be 254 characters or fewer.")]
    public string Identifier { get; set; } = string.Empty;
}
