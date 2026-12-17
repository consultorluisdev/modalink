using System.ComponentModel.DataAnnotations;

public class PayInstallmentDto
{
    [Range(typeof(decimal), "0.01", "79228162514264337593543950335")]
    public decimal? Amount { get; set; }

    [MaxLength(20)]
    public string? Method { get; set; }
}
