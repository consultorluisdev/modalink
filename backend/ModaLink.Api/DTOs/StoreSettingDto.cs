using System.ComponentModel.DataAnnotations;

public class StoreSettingDto
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string StoreName { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(300)]
    public string? Address { get; set; }

    [MaxLength(500)]
    public string? LogoUrl { get; set; }
}
