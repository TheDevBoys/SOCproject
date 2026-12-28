using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Enums;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/tickets")]
public class TicketExportController : ControllerBase
{
    private const int MaxExportRows = 5000;

    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;
    private readonly IAuditService _audit;

    public TicketExportController(SocDbContext context, ICustomerScope customerScope, IAuditService audit)
    {
        _context = context;
        _customerScope = customerScope;
        _audit = audit;
    }

    [HttpGet("export")]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async Task<IActionResult> ExportCsv([FromQuery] TicketFilterDto filter, CancellationToken cancellationToken)
    {
        var error = TicketFilters.Validate(filter);
        if (error != null)
        {
            return BadRequest(error);
        }

        if (filter.CustomerId.HasValue)
        {
            if (!await _context.Customers.AnyAsync(c => c.Id == filter.CustomerId.Value, cancellationToken))
            {
                return NotFound();
            }

            if (!await _customerScope.CanAccessAsync(User, filter.CustomerId.Value))
            {
                return Forbid();
            }
        }

        var query = await TicketFilters.ApplyAsync(_context.Tickets.AsNoTracking(), filter, _customerScope, User);
        var total = await query.CountAsync(cancellationToken);

        var tickets = await query
            .OrderBy(t => t.Id)
            .Take(MaxExportRows)
            .Select(t => new
            {
                t.Id,
                t.Title,
                CustomerName = t.Customer.Name,
                t.Status,
                t.Priority,
                t.Severity,
                t.Tier,
                AssignedUserName = t.AssignedUser != null ? t.AssignedUser.Name : string.Empty,
                AlertCount = t.Alerts.Count,
                t.CreatedAt,
                t.ClosedAt
            })
            .ToListAsync(cancellationToken);

        var csv = new StringBuilder();
        csv.AppendLine("Case,Title,Customer,Status,Priority,Severity,Tier,Assigned to,Alerts,Created (UTC),Closed (UTC)");
        foreach (var ticket in tickets)
        {
            var cells = new List<string>
            {
                Csv(AuditTargets.CaseReference(ticket.Id)),
                Csv(ticket.Title),
                Csv(ticket.CustomerName),
                Csv(ticket.Status),
                Csv(ticket.Priority),
                Csv(ticket.Severity.ToString()),
                Csv(ticket.Tier.ToString()),
                Csv(ticket.AssignedUserName),
                Csv(ticket.AlertCount.ToString()),
                Csv(ticket.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                Csv(ticket.ClosedAt?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? string.Empty)
            };
            csv.AppendLine(string.Join(',', cells));
        }

        await _audit.WriteAsync(new AuditEvent(AuditCategory.Case, AuditActions.CasesExported)
        {
            TargetType = AuditTargets.Case,
            TargetName = "Case list",
            CustomerId = filter.CustomerId,
            Details = total > MaxExportRows
                ? $"{tickets.Count} of {total} cases exported as CSV, the limit is {MaxExportRows}"
                : $"{tickets.Count} cases exported as CSV"
        }, cancellationToken);

        // GetPreamble geeft de BOM, zodat Excel de tekens goed leest
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(bytes, "text/csv", $"cases-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv");
    }

    [HttpGet("{id:int}/export")]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async Task<IActionResult> ExportPdf(int id, CancellationToken cancellationToken)
    {
        var ticket = await _context.Tickets
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new
            {
                t.Id,
                t.Title,
                t.Description,
                t.Status,
                t.Priority,
                t.Severity,
                t.Tier,
                t.CustomerId,
                CustomerName = t.Customer.Name,
                AssignedUserName = t.AssignedUser != null ? t.AssignedUser.Name : "Not assigned",
                t.CreatedAt,
                t.ClosedAt
            })
            .FirstOrDefaultAsync(cancellationToken);

        // Bestaat niet, of hoort bij een klant waar je geen toegang toe hebt: allebei 404,
        // net als bij GET /api/tickets/{id}. Een 403 zou verraden dat het ticket bestaat.
        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return NotFound();
        }

        var canReadAlerts = Permissions.IsSuperuser(User) || User.HasClaim(Permissions.ClaimType, Permissions.Alerts.Read);
        var alerts = await _context.Alerts
            .AsNoTracking()
            .Where(a => canReadAlerts && a.TicketId == id)
            .OrderBy(a => a.Timestamp)
            .Select(a => new { a.Id, a.Title, a.Severity, a.Source, a.Status, a.Timestamp })
            .ToListAsync(cancellationToken);

        var isCustomer = User.HasClaim(Permissions.RoleClaimType, nameof(UserRole.Customer));
        var history = await _context.TicketHistories
            .AsNoTracking()
            .Where(h => h.TicketId == id)
            .Where(h => !isCustomer || h.Action != "Internal message posted")
            .OrderBy(h => h.Timestamp)
            // Een interne reden (#162) alleen voor medewerkers.
            .Select(h => new { h.Timestamp, UserName = h.User.Name, Action = !isCustomer && h.Reason != null ? h.Action + ": " + h.Reason : h.Action })
            .ToListAsync(cancellationToken);

        var reference = AuditTargets.CaseReference(ticket.Id);

        var pdf = Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(text => text.FontSize(10));

                page.Header().Column(header =>
                {
                    header.Item().Text(reference).FontSize(10).FontColor(Colors.Grey.Darken1);
                    header.Item().Text(ticket.Title).FontSize(18).Bold();
                });

                page.Content().PaddingTop(15).Column(content =>
                {
                    content.Spacing(5);

                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(110);
                            columns.RelativeColumn();
                        });

                        void Row(string label, string value)
                        {
                            table.Cell().PaddingVertical(2).Text(label).Bold();
                            table.Cell().PaddingVertical(2).Text(value);
                        }

                        Row("Customer", ticket.CustomerName);
                        Row("Status", ticket.Status);
                        Row("Priority", ticket.Priority);
                        Row("Severity", ticket.Severity.ToString());
                        Row("Tier", ticket.Tier.ToString());
                        Row("Assigned to", ticket.AssignedUserName);
                        Row("Created (UTC)", Time(ticket.CreatedAt));
                        Row("Closed (UTC)", ticket.ClosedAt.HasValue ? Time(ticket.ClosedAt.Value) : "Not closed");
                    });

                    content.Item().PaddingTop(10).Text("Description").FontSize(13).Bold();
                    content.Item().Text(string.IsNullOrWhiteSpace(ticket.Description) ? "No description." : ticket.Description);

                    if (canReadAlerts)
                    {
                        content.Item().PaddingTop(10).Text($"Alerts ({alerts.Count})").FontSize(13).Bold();

                        if (alerts.Count == 0)
                        {
                            content.Item().Text("No alerts are linked to this case.");
                        }
                        else
                        {
                            content.Item().Table(table =>
                            {
                                table.ColumnsDefinition(columns =>
                                {
                                    columns.ConstantColumn(60);
                                    columns.RelativeColumn(3);
                                    columns.RelativeColumn();
                                    columns.RelativeColumn();
                                    columns.RelativeColumn();
                                    columns.ConstantColumn(90);
                                });

                                table.Header(row =>
                                {
                                    foreach (var title in new[] { "Alert", "Title", "Severity", "Source", "Status", "Time (UTC)" })
                                    {
                                        row.Cell().BorderBottom(1).PaddingBottom(3).Text(title).Bold();
                                    }
                                });

                                foreach (var alert in alerts)
                                {
                                    table.Cell().PaddingVertical(2).Text(AuditTargets.AlertReference(alert.Id));
                                    table.Cell().PaddingVertical(2).Text(alert.Title);
                                    table.Cell().PaddingVertical(2).Text(alert.Severity.ToString());
                                    table.Cell().PaddingVertical(2).Text(alert.Source);
                                    table.Cell().PaddingVertical(2).Text(alert.Status);
                                    table.Cell().PaddingVertical(2).Text(Time(alert.Timestamp));
                                }
                            });
                        }
                    }

                    content.Item().PaddingTop(10).Text("History").FontSize(13).Bold();

                    if (history.Count == 0)
                    {
                        content.Item().Text("Nothing has happened on this case yet.");
                    }
                    else
                    {
                        content.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(90);
                                columns.ConstantColumn(110);
                                columns.RelativeColumn();
                            });

                            table.Header(row =>
                            {
                                foreach (var title in new[] { "Time (UTC)", "By", "Action" })
                                {
                                    row.Cell().BorderBottom(1).PaddingBottom(3).Text(title).Bold();
                                }
                            });

                            foreach (var item in history)
                            {
                                table.Cell().PaddingVertical(2).Text(Time(item.Timestamp));
                                table.Cell().PaddingVertical(2).Text(item.UserName);
                                table.Cell().PaddingVertical(2).Text(item.Action);
                            }
                        });
                    }
                });

                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span($"{reference} · exported {Time(DateTime.UtcNow)} UTC · page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf();

        await _audit.WriteAsync(new AuditEvent(AuditCategory.Case, AuditActions.CaseExported)
        {
            TargetType = AuditTargets.Case,
            TargetId = ticket.Id.ToString(),
            TargetName = reference,
            CustomerId = ticket.CustomerId,
            Details = "Exported as PDF"
        }, cancellationToken);

        return File(pdf, "application/pdf", $"{reference}.pdf");
    }

    private static string Time(DateTime value) => value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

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
}
