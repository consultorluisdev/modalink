using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ModaLink.Api.Data;
using ModaLink.Api.Common;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ReportsController : ControllerBase
{
    private readonly AppDbContext _context;

    public ReportsController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet("sales")]
    public async Task<IActionResult> GetSales([FromQuery] string? period)
    {
        var now = DateTime.UtcNow;
        var fromDate = period?.ToLower() switch
        {
            "week" => now.AddDays(-7),
            "month" => now.AddMonths(-1),
            "quarter" => now.AddMonths(-3),
            "year" => now.AddYears(-1),
            _ => now.AddMonths(-1)
        };

        var ordersQuery = _context.Orders
            .AsNoTracking()
            .Where(o => o.CreatedAt >= fromDate && o.Status != OrderStatuses.Cancelled);

        // Regra contábil: à vista = Total; crediário = entrada + total financiado com juros.
        var totalVendido = await ordersQuery.SumAsync(o =>
            o.TotalWithInterest == null
                ? o.Total
                : (o.DownPayment ?? 0m) + o.TotalWithInterest.Value);

        var vendasPorPeriodoRaw = await ordersQuery
            .GroupBy(o => new { o.CreatedAt.Year, o.CreatedAt.Month })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                valor = g.Sum(o =>
                    o.TotalWithInterest == null
                        ? o.Total
                        : (o.DownPayment ?? 0m) + o.TotalWithInterest.Value)
            })
            .OrderBy(x => x.Year)
            .ThenBy(x => x.Month)
            .ToListAsync();

        var vendasPorPeriodo = vendasPorPeriodoRaw
            .Select(x => new
            {
                mes = $"{x.Year:D4}-{x.Month:D2}",
                valor = x.valor
            })
            .ToList();

        var topProducts = await _context.OrderItems
            .AsNoTracking()
            .Where(i => i.Order != null
                        && i.Order.CreatedAt >= fromDate
                        && i.Order.Status != OrderStatuses.Cancelled)
            .GroupBy(i => new { i.ProductId, Name = i.Product!.Title })
            .Select(g => new
            {
                nome = g.Key.Name,
                quantidade = g.Sum(i => i.Quantity),
                valor = g.Sum(i => i.TotalPrice)
            })
            .OrderByDescending(p => p.quantidade)
            .Take(5)
            .ToListAsync();

        return Ok(new
        {
            totalVendido,
            vendasPorPeriodo,
            produtosMaisVendidos = topProducts
        });
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary()
    {
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var monthOrders = _context.Orders
            .AsNoTracking()
            .Where(o => o.CreatedAt >= monthStart && o.Status != OrderStatuses.Cancelled);

        var salesThisMonth = await monthOrders.SumAsync(o =>
            o.TotalWithInterest == null
                ? o.Total
                : (o.DownPayment ?? 0m) + o.TotalWithInterest.Value);

        var ordersThisMonth = await monthOrders.CountAsync();

        var totalProducts = await _context.Products.CountAsync();
        var totalCustomers = await _context.Customers.CountAsync();
        var pendingInstallments = await _context.Installments
            .Where(i => !i.IsPaid && i.Order!.Status != OrderStatuses.Cancelled)
            .CountAsync();

        return Ok(new
        {
            salesThisMonth,
            ordersThisMonth,
            totalProducts,
            totalCustomers,
            pendingInstallments
        });
    }
}
