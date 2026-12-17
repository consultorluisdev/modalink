using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using ModaLink.Api.Data;
using ModaLink.Api.Common;
using ModaLink.Api.Models;
using ModaLink.Api.Services;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class FinancesController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly OrderStatusService _orderStatusService;

    public FinancesController(AppDbContext context, OrderStatusService orderStatusService)
    {
        _context = context;
        _orderStatusService = orderStatusService;
    }

    [HttpGet("receivable")]
    public async Task<IActionResult> GetReceivable()
    {
        var installments = await _context.Installments
            .Include(i => i.Order)
            .ThenInclude(o => o!.Customer)
            .Include(i => i.Payments)
            .Where(i => i.Order != null && i.Order.Status != OrderStatuses.Cancelled)
            .OrderBy(i => i.DueDate)
            .ToListAsync();

        var now = DateTime.UtcNow;
        var totalReceivable = installments.Sum(GetOutstandingAmount);
        var paymentsThisMonth = await _context.Payments
            .Where(p => p.ReversedAt == null && p.PaidAt.Month == now.Month && p.PaidAt.Year == now.Year)
            .Select(p => p.Amount)
            .ToListAsync();
        var totalPaidThisMonth = paymentsThisMonth.Sum();
        var overdue = installments
            .Where(i => !i.IsPaid && i.DueDate < now)
            .Sum(GetOutstandingAmount);
        var dueSoon = installments
            .Where(i => !i.IsPaid && i.DueDate >= now)
            .Sum(GetOutstandingAmount);

        var items = installments.Select(i => new
        {
            i.Id,
            i.InstallmentNumber,
            Amount = GetOutstandingAmount(i),
            OriginalAmount = i.Amount,
            i.DueDate,
            i.IsPaid,
            i.PaidAt,
            PaidAmount = GetPaidAmount(i),
            OrderId = i.Order!.Id,
            CustomerName = i.Order.Customer?.Name ?? "Consumidor Final"
        }).ToList();

        return Ok(new
        {
            totalReceivable,
            totalPaidThisMonth,
            overdue,
            dueSoon,
            items
        });
    }

    [HttpGet("receivable/summary")]
    public async Task<IActionResult> GetSummary()
    {
        var installments = await _context.Installments
            .Include(i => i.Payments)
            .Where(i => i.Order != null && i.Order.Status != OrderStatuses.Cancelled)
            .ToListAsync();
        var now = DateTime.UtcNow;
        var totalPending = installments.Sum(GetOutstandingAmount);
        var overdueCount = installments.Count(i => !i.IsPaid && i.DueDate < now);
        var receivedPaymentsThisMonth = await _context.Payments
            .Where(p => p.ReversedAt == null && p.PaidAt.Month == now.Month && p.PaidAt.Year == now.Year)
            .Select(p => p.Amount)
            .ToListAsync();
        var receivedThisMonth = receivedPaymentsThisMonth.Sum();
        var totalInstallments = installments.Count;
        var paidInstallments = installments.Count(i => i.IsPaid);

        return Ok(new
        {
            totalPending,
            overdueCount,
            receivedThisMonth,
            totalInstallments,
            paidInstallments
        });
    }

    [HttpPost("installments/{id}/pay")]
    [Authorize(Roles = "Administrador,Vendedor")]
    public async Task<IActionResult> PayInstallment(int id, [FromBody] PayInstallmentDto? dto)
    {
        var installment = await _context.Installments
            .Include(i => i.Order)
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (installment == null)
            return NotFound(new { message = "Parcela não encontrada" });

        var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var existingPayment = await _context.Payments
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.IdempotencyKey == idempotencyKey);

            if (existingPayment != null)
            {
                if (existingPayment.InstallmentId != installment.Id)
                    return Conflict(new { message = "Idempotency-Key já utilizada em outro pagamento" });

                return Ok(new
                {
                    message = "Pagamento já registrado",
                    installment.IsPaid,
                    PaidAmount = GetPaidAmount(installment),
                    OutstandingAmount = GetOutstandingAmount(installment),
                    idempotent = true
                });
            }
        }

        if (installment.IsPaid)
            return Conflict(new { message = "Parcela já está paga"});

        if (!PaymentMethods.TryNormalize(dto?.Method, out var method) || method == PaymentMethods.Crediario)
            return BadRequest(new { message = "Informe uma forma de recebimento válida" });

        var paidBefore = GetPaidAmount(installment);
        var outstanding = installment.Amount - paidBefore;
        var amount = dto?.Amount ?? outstanding;
        if (amount <= 0)
            return BadRequest(new { message = "Valor informado deve ser maior que zero" });
        if (amount > outstanding)
            return BadRequest(new { message = "Valor informado não pode ser maior que o saldo da parcela" });

        var now = DateTime.UtcNow;
        var paidTotal = paidBefore + amount;
        var order = installment.Order ?? await _context.Orders.FindAsync(installment.OrderId);
        if (order is null)
            return NotFound(new { message = "Venda da parcela não encontrada" });

        if (order.Status == OrderStatuses.Cancelled)
            return Conflict(new { message = "Não é possível receber parcela de venda cancelada" });

        var userId = GetUserId();
        var cashRegister = userId is null
            ? null
            : await _context.CashRegisters.FirstOrDefaultAsync(
                register => register.UserId == userId && register.Status == "Open");
        if (method == PaymentMethods.Dinheiro && cashRegister is null)
            return Conflict(new { message = "Abra o caixa antes de receber em dinheiro" });

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            _context.Payments.Add(new Payment
            {
                OrderId = order.Id,
                InstallmentId = installment.Id,
                Amount = amount,
                Method = method,
                PaidAt = now,
                UserId = userId,
                CashRegisterId = cashRegister?.Id,
                IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey
            });

            installment.PaidAmount = paidTotal;
            installment.IsPaid = paidTotal >= installment.Amount;
            installment.PaidAt = installment.IsPaid ? now : null;

            await _context.SaveChangesAsync();
            await _orderStatusService.RecalculateAsync(order.Id);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();

            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                var existingPayment = await _context.Payments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.IdempotencyKey == idempotencyKey);

                if (existingPayment is not null && existingPayment.InstallmentId == installment.Id)
                {
                    return Ok(new
                    {
                        message = "Pagamento já registrado",
                        installment.IsPaid,
                        PaidAmount = GetPaidAmount(installment),
                        OutstandingAmount = GetOutstandingAmount(installment),
                        idempotent = true
                    });
                }
            }

            throw;
        }

        return Ok(new
        {
            message = installment.IsPaid ? "Parcela quitada com sucesso" : "Pagamento parcial registrado com sucesso",
            installment.IsPaid,
            PaidAmount = installment.PaidAmount,
            OutstandingAmount = Math.Max(0m, installment.Amount - paidTotal)
        });
    }

    [HttpPost("installments/{id}/unpay")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> UnpayInstallment(int id)
    {
        var installment = await _context.Installments
            .Include(i => i.Order)
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == id);
        if (installment == null)
            return NotFound(new { message = "Parcela não encontrada" });

        var order = installment.Order ?? await _context.Orders.FindAsync(installment.OrderId);
        if (order is not null && order.Status == OrderStatuses.Cancelled)
            return Conflict(new { message = "Não é possível reabrir parcela de venda cancelada" });

        if (installment.Payments.All(p => p.ReversedAt != null) && !installment.IsPaid)
            return Conflict(new { message = "Parcela já está em aberto"});

        var now = DateTime.UtcNow;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        foreach (var payment in installment.Payments.Where(p => p.ReversedAt == null))
            payment.ReversedAt = now;

        installment.IsPaid = false;
        installment.PaidAt = null;
        installment.PaidAmount = null;

        await _context.SaveChangesAsync();

        if (order is not null)
        {
            await _orderStatusService.RecalculateAsync(order.Id);
            await _context.SaveChangesAsync();
        }

        await transaction.CommitAsync();

        return Ok(new { message = "Parcela reaberta" });
    }

    [HttpGet("customer/{customerId}")]
    public async Task<IActionResult> GetCustomerBalance(int customerId)
    {
        var installments = await _context.Installments
            .Include(i => i.Order)
            .Include(i => i.Payments)
            .Where(i => i.Order != null
                        && i.Order.CustomerId == customerId
                        && i.Order.Status != OrderStatuses.Cancelled)
            .OrderBy(i => i.DueDate)
            .ToListAsync();

        var totalOwed = installments.Sum(GetOutstandingAmount);
        var overdue = installments.Where(i => !i.IsPaid && i.DueDate < DateTime.UtcNow).Sum(GetOutstandingAmount);

        return Ok(new
        {
            totalOwed,
            overdue,
            installmentsCount = installments.Count,
            pendingCount = installments.Count(i => !i.IsPaid),
            items = installments.Select(i => new
            {
                i.Id,
                i.InstallmentNumber,
                Amount = GetOutstandingAmount(i),
                OriginalAmount = i.Amount,
                i.DueDate,
                i.IsPaid,
                i.PaidAt,
                PaidAmount = GetPaidAmount(i),
                OrderId = i.Order!.Id
            })
        });
    }

    private static decimal GetPaidAmount(Installment installment)
    {
        var recordedPayments = installment.Payments
            .Where(p => p.ReversedAt == null)
            .Sum(p => p.Amount);

        if (recordedPayments > 0)
            return Math.Min(recordedPayments, installment.Amount);

        if (installment.IsPaid)
            return Math.Min(installment.PaidAmount ?? installment.Amount, installment.Amount);

        return Math.Min(installment.PaidAmount ?? 0m, installment.Amount);
    }

    private static decimal GetOutstandingAmount(Installment installment)
        => Math.Max(0m, installment.Amount - GetPaidAmount(installment));

    private int? GetUserId()
    {
        var value = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                    ?? User.FindFirst("sub")?.Value;
        return int.TryParse(value, out var id) ? id : null;
    }
}
