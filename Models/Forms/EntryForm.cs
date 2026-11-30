using System.ComponentModel.DataAnnotations;

namespace Keepsake.Models.Forms;

public class EntryForm
{
    [Required(ErrorMessage = "Give this entry a title.")]
    [StringLength(120, ErrorMessage = "Title must be 120 characters or fewer.")]
    [RegularExpression(@".*\S.*", ErrorMessage = "Title cannot be blank spaces.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(200000, ErrorMessage = "Entry content exceeds the maximum size.")]
    public string ContentHtml { get; set; } = string.Empty;
}
