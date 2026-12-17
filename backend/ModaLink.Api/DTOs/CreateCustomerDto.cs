using System.ComponentModel.DataAnnotations;

public class CreateCustomerDto
{
    [Required, StringLength(200, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [EmailAddress, MaxLength(200)]
    public string? Email { get; set; }

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(30)]
    public string? WhatsApp { get; set; }

    [MaxLength(100)]
    public string? Instagram { get; set; }

    public DateTime? BirthDate { get; set; }

    [MaxLength(1000)]
    public string? Notes { get; set; }

    [Range(typeof(decimal), "0", "79228162514264337593543950335")]
    public decimal? CreditLimit { get; set; }
}
