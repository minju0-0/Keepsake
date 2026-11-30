using System.ComponentModel.DataAnnotations;

namespace Keepsake.Models.Forms;

public class JournalForm
{
    [Required(ErrorMessage = "Give your journal a title.")]
    [StringLength(80, ErrorMessage = "Title must be 80 characters or fewer.")]
    [RegularExpression(@".*\S.*", ErrorMessage = "Title cannot be blank spaces.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(240, ErrorMessage = "Description must be 240 characters or fewer.")]
    public string Description { get; set; } = string.Empty;
}
