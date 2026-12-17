using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

public class ProductCreateDto
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string Description { get; set; } = string.Empty;

    [Range(typeof(decimal), "0", "79228162514264337593543950335")]
    public decimal Price { get; set; }

    [MaxLength(100)]
    public string? Category { get; set; }

    [Range(0, int.MaxValue)]
    public int Stock { get; set; }

    public IFormFile? Image { get; set; }
}
