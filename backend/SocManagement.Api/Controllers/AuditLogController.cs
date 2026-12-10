using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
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

    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;
    private readonly IAuditService _audit;

    public AuditLogController(SocDbContext context, ICustomerScope customerScope, IAuditService audit)
    {
        _context = context;
        _customerScope = customerScope;
        _audit = audit;
    }

    // GET api/audit-log?search=...&hours=24&userId=...&customerId=1&category=Case&page=1&pageSize=25
    [HttpGet]
    [Authorize(Policy = Permissions.Audit.Read)]
    public async Task<ActionResult<AuditLogPageDto>> GetAuditLog([FromQuery] AuditLogFilterDto filter)
    {
        var query = await FilteredAsync(filter);

        var totalCount = await query.CountAsync();

        // Math.Clamp houdt het tussen 1 en 100 regels per pagina.
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var page = Math.Max(filter.Page, 1);

        var items = await query
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(ToDto)
            .ToListAsync();

        return Ok(new AuditLogPageDto { Items = items, TotalCount = totalCount, Page = page, PageSize = pageSize });
    }

    // GET api/audit-log/users
    // De gebruikers die in de audit log voorkomen, voor het filter "User".
    [HttpGet("users")]
    [Authorize(Policy = Permissions.Audit.Read)]
    public async Task<ActionResult<List<AuditLogUserDto>>> GetUsers()
    {
        var users = await (await FilteredAsync(new AuditLogFilterDto()))
            .Where(a => a.UserId != null)
            .GroupBy(a => new { a.UserId, a.UserName })
            .OrderBy(g => g.Key.UserName)
            .Select(g => new AuditLogUserDto { UserId = g.Key.UserId!.Value, UserName = g.Key.UserName })
            .ToListAsync();

        return Ok(users);
    }

    // GET api/audit-log/export?...dezelfde filters...
    // Geeft een CSV-bestand. Het exporteren zelf komt ook in de audit log.
    [HttpGet("export")]
    [Authorize(Policy = Permissions.Audit.Read)]
    public async Task<IActionResult> Export([FromQuery] AuditLogFilterDto filter)
    {
        var rows = await (await FilteredAsync(filter))
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Take(MaxExportRows)
            .Select(ToDto)
            .ToListAsync();

        var csv = new StringBuilder();
        csv.AppendLine("Timestamp (UTC),User,Category,Action,Object,Customer,IP address");
        foreach (var row in rows)
        {
            csv.AppendLine(string.Join(',',
                Csv(row.OccurredAt.ToString("yyyy-MM-dd HH:mm:ss")),
                Csv(row.UserName),
                Csv(row.Category.ToString()),
                Csv(row.Action),
                Csv(row.Target),
                Csv(row.CustomerName ?? string.Empty),
                Csv(row.IpAddress)));
        }

        await _audit.AddAsync(User, HttpContext.Connection.RemoteIpAddress?.ToString(), AuditCategory.AuditLog,
            "Audit log exported", $"{rows.Count} entries");
        await _context.SaveChangesAsync();

        // UTF-8 met BOM, zodat Excel de tekens goed leest.
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(bytes, "text/csv", $"audit-log-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv");
    }

    // Past klantscheiding en filters toe. Regels zonder klant (bijvoorbeeld inloggen)
    // ziet iedereen met audit.read; regels van een klant alleen wie bij die klant mag.
    private async Task<IQueryable<AuditLog>> FilteredAsync(AuditLogFilterDto filter)
    {
        var allowed = await _customerScope.GetAllowedCustomerIdsAsync(User);
        IQueryable<AuditLog> query = _context.AuditLogs;

        if (allowed != null)
        {
            query = query.Where(a => a.CustomerId == null || allowed.Contains(a.CustomerId.Value));
        }

        if (filter.Hours is > 0)
        {
            var since = DateTime.UtcNow.AddHours(-filter.Hours.Value);
            query = query.Where(a => a.OccurredAt >= since);
        }

        if (filter.UserId.HasValue)
        {
            query = query.Where(a => a.UserId == filter.UserId.Value);
        }

        if (filter.CustomerId.HasValue)
        {
            query = query.Where(a => a.CustomerId == filter.CustomerId.Value);
        }

        if (filter.Category.HasValue)
        {
            query = query.Where(a => a.Category == filter.Category.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(a =>
                a.Action.Contains(search) ||
                a.Target.Contains(search) ||
                a.UserName.Contains(search) ||
                a.IpAddress.Contains(search));
        }

        return query;
    }

    // Een waarde veilig in een CSV-cel: aanhalingstekens verdubbelen, en een formule-teken
    // aan het begin onschadelijk maken (CSV-injectie in Excel).
    private static string Csv(string value)
    {
        if (value.Length > 0 && "=+-@".Contains(value[0]))
        {
            value = "'" + value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    private static readonly System.Linq.Expressions.Expression<Func<AuditLog, AuditLogDto>> ToDto = a => new AuditLogDto
    {
        Id = a.Id,
        OccurredAt = a.OccurredAt,
        UserId = a.UserId,
        UserName = a.UserName,
        Category = a.Category,
        Action = a.Action,
        Target = a.Target,
        CustomerId = a.CustomerId,
        CustomerName = a.Customer != null ? a.Customer.Name : null,
        IpAddress = a.IpAddress
    };
}
