using System.Linq.Expressions;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs.AuditLog;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

// De audit log: wie deed wat, wanneer en vanaf welk IP-adres. Alleen lezen en exporteren.
[ApiController]
[Authorize]
[Route("api/audit-log")]
public class AuditLogController : ControllerBase
{
    // Maximaal aantal regels in één export.
    private const int MaxExportRows = 5000;
    private const int MaxSearchLength = 100;

    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;
    private readonly IAuditService _audit;

    public AuditLogController(SocDbContext context, ICustomerScope customerScope, IAuditService audit)
    {
        _context = context;
        _customerScope = customerScope;
        _audit = audit;
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Audit.Read)]
    public async Task<ActionResult<AuditLogPageDto>> GetAuditLog([FromQuery] AuditLogFilterDto filter, CancellationToken cancellationToken)
    {
        var query = await FilteredAsync(filter);

        var totalCount = await query.CountAsync(cancellationToken);

        // Math.Clamp houdt het tussen 1 en 100 regels per pagina.
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var page = Math.Max(filter.Page, 1);

        var items = await query
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Skip((int)Math.Min((page - 1L) * pageSize, int.MaxValue))
            .Take(pageSize)
            .Select(ToDto(CanViewIpAddresses))
            .ToListAsync(cancellationToken);

        return Ok(new AuditLogPageDto
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            CanViewIpAddresses = CanViewIpAddresses
        });
    }

    [HttpGet("users")]
    [Authorize(Policy = Permissions.Audit.Read)]
    public async Task<ActionResult<List<AuditLogActorDto>>> GetActors(CancellationToken cancellationToken)
    {
        var actors = await (await FilteredAsync(new AuditLogFilterDto()))
            .Where(a => a.ActorId != null)
            .GroupBy(a => a.ActorId)
            .Select(g => new AuditLogActorDto
            {
                ActorId = g.Key!.Value,
                ActorName = g.OrderByDescending(a => a.OccurredAt).Select(a => a.ActorName).First()
            })
            .OrderBy(a => a.ActorName)
            .Take(500)
            .ToListAsync(cancellationToken);

        return Ok(actors);
    }

    [HttpGet("export")]
    [Authorize(Policy = Permissions.Audit.Read)]
    public async Task<IActionResult> Export([FromQuery] AuditLogFilterDto filter, CancellationToken cancellationToken)
    {
        if (filter.CustomerId is int customerId &&
            (customerId <= 0 || !await _customerScope.CanAccessAsync(User, customerId) ||
             !await _context.Customers.AnyAsync(c => c.Id == customerId, cancellationToken)))
        {
            return NotFound();
        }

        var includeIp = CanViewIpAddresses;
        var rows = await (await FilteredAsync(filter))
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Take(MaxExportRows)
            .Select(ToDto(includeIp))
            .ToListAsync(cancellationToken);

        var csv = new StringBuilder();
        csv.AppendLine(includeIp
            ? "Timestamp (UTC),Actor,Category,Action,Target,Customer,Result,IP address"
            : "Timestamp (UTC),Actor,Category,Action,Target,Customer,Result");
        foreach (var row in rows)
        {
            var cells = new List<string>
            {
                Csv(row.OccurredAt.ToString("yyyy-MM-dd HH:mm:ss")),
                Csv(row.ActorName),
                Csv(row.Category.ToString()),
                Csv(row.Action),
                Csv(row.TargetName ?? row.TargetId ?? string.Empty),
                Csv(row.CustomerName ?? string.Empty),
                Csv(row.Success switch { true => "Success", false => "Failure", null => "Not recorded" })
            };
            if (includeIp)
            {
                cells.Add(Csv(row.IpAddress ?? string.Empty));
            }
            csv.AppendLine(string.Join(',', cells));
        }

        await _audit.AddAsync(new AuditEvent(AuditCategory.AuditLog, AuditActions.AuditLogExported)
        {
            TargetType = AuditTargets.AuditLog,
            TargetName = "Audit log",
            CustomerId = filter.CustomerId,
            Details = $"{rows.Count} entries exported"
        }, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);

        // UTF-8 met BOM, zodat Excel de tekens goed leest.
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(bytes, "text/csv", $"audit-log-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv");
    }

    private bool CanViewIpAddresses => Permissions.IsSuperuser(User);

    private async Task<IQueryable<AuditLog>> FilteredAsync(AuditLogFilterDto filter)
    {
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);
        IQueryable<AuditLog> query = _context.AuditLogs.AsNoTracking();

        if (allowed != null)
        {
            query = query.Where(a => a.CustomerId != null && allowed.Contains(a.CustomerId.Value));
        }

        if (filter.Hours is > 0)
        {
            var since = DateTime.UtcNow.AddHours(-Math.Min(filter.Hours.Value, 24 * 3650));
            query = query.Where(a => a.OccurredAt >= since);
        }

        if (filter.From.HasValue)
        {
            query = query.Where(a => a.OccurredAt >= filter.From.Value);
        }

        if (filter.To.HasValue)
        {
            query = query.Where(a => a.OccurredAt <= filter.To.Value);
        }

        if (filter.ActorId.HasValue)
        {
            query = query.Where(a => a.ActorId == filter.ActorId.Value);
        }

        if (filter.CustomerId.HasValue)
        {
            query = query.Where(a => a.CustomerId == filter.CustomerId.Value);
        }

        if (filter.Category.HasValue)
        {
            query = query.Where(a => a.Category == filter.Category.Value);
        }

        query = filter.Result switch
        {
            AuditResultFilter.Success => query.Where(a => a.Success == true),
            AuditResultFilter.Failure => query.Where(a => a.Success == false),
            AuditResultFilter.Unknown => query.Where(a => a.Success == null),
            _ => query
        };

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            if (search.Length > MaxSearchLength)
            {
                search = search[..MaxSearchLength];
            }

            var includeIp = CanViewIpAddresses;
            query = query.Where(a =>
                a.Action.Contains(search) ||
                (a.TargetName != null && a.TargetName.Contains(search)) ||
                (a.TargetId != null && a.TargetId.Contains(search)) ||
                a.ActorName.Contains(search) ||
                (includeIp && a.IpAddress != null && a.IpAddress.Contains(search)));
        }

        return query;
    }

    // Een waarde veilig in een CSV-cel: aanhalingstekens verdubbelen, en een formule-teken
    // aan het begin onschadelijk maken (CSV-injectie in Excel).
    private static string Csv(string value)
    {
        var trimmed = value.TrimStart();
        if (trimmed.Length > 0 && "=+-@\t\r|%".Contains(trimmed[0]))
        {
            value = "'" + value;
        }

        value = value.Replace("\r", " ").Replace("\n", " ");
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private static Expression<Func<AuditLog, AuditLogDto>> ToDto(bool includeIp) => a => new AuditLogDto
    {
        Id = a.Id,
        OccurredAt = a.OccurredAt,
        ActorId = a.ActorId,
        ActorName = a.ActorName,
        Category = a.Category,
        Action = a.Action,
        TargetType = a.TargetType,
        TargetId = a.TargetId,
        TargetName = a.TargetName,
        CustomerId = a.CustomerId,
        CustomerName = a.Customer != null ? a.Customer.Name : null,
        IpAddress = includeIp ? a.IpAddress : null,
        Success = a.Success,
        Details = a.Details
    };
}
