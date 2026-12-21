using System.Globalization;
using System.Security.Claims;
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
[Route("api/tickets/{id:int}/report")]
public class IncidentReportController : ControllerBase
{
    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;
    private readonly IAuditService _audit;

    public IncidentReportController(SocDbContext context, ICustomerScope customerScope, IAuditService audit)
    {
        _context = context;
        _customerScope = customerScope;
        _audit = audit;
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Tickets.Update)]
    public async Task<IActionResult> CreateReport(int id, CreateIncidentReportDto dto, CancellationToken cancellationToken)
    {
        var ticket = await _context.Tickets.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier))
        {
            return Forbid();
        }

        if (ticket.Status != TicketStatuses.Closed)
        {
            return Conflict("A report can only be made for a closed case.");
        }

        if (await _context.IncidentReports.AnyAsync(r => r.TicketId == id, cancellationToken))
        {
            return Conflict("This case already has a report.");
        }

        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var now = DateTime.UtcNow;

        _context.IncidentReports.Add(new IncidentReport
        {
            TicketId = ticket.Id,
            Summary = dto.Summary.Trim(),
            Recommendations = string.IsNullOrWhiteSpace(dto.Recommendations) ? null : dto.Recommendations.Trim(),
            CreatedAt = now,
            CreatedById = userId
        });

        _context.TicketHistories.Add(new TicketHistory
        {
            TicketId = ticket.Id,
            UserId = userId,
            Action = "Incident report created",
            Timestamp = now
        });

        await _audit.AddAsync(new AuditEvent(AuditCategory.Case, AuditActions.CaseReportCreated)
        {
            TargetType = AuditTargets.Case,
            TargetId = ticket.Id.ToString(),
            TargetName = AuditTargets.CaseReference(ticket.Id),
            CustomerId = ticket.CustomerId
        }, cancellationToken);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Conflict("This case already has a report.");
        }

        return NoContent();
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async Task<IActionResult> DownloadReport(int id, CancellationToken cancellationToken)
    {
        var ticket = await _context.Tickets
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new
            {
                t.Id,
                t.Title,
                t.Priority,
                t.Severity,
                t.CustomerId,
                CustomerName = t.Customer.Name,
                t.CreatedAt,
                t.ClosedAt,
                t.Sla,
                Report = t.Report == null ? null : new
                {
                    t.Report.Summary,
                    t.Report.Recommendations,
                    t.Report.CreatedAt,
                    CreatedByName = t.Report.CreatedBy.Name
                }
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId) || ticket.Report == null)
        {
            return NotFound();
        }

        var canReadAlerts = Permissions.IsSuperuser(User) || User.HasClaim(Permissions.ClaimType, Permissions.Alerts.Read);
        var alerts = await _context.Alerts
            .AsNoTracking()
            .Where(a => canReadAlerts && a.TicketId == id)
            .OrderBy(a => a.Timestamp)
            .Select(a => new { a.Id, a.Title, a.Severity, a.Timestamp })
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

        var sla = ticket.Sla == null ? null : SlaTimers.Evaluate(ticket.Sla, ticket.ClosedAt ?? DateTime.UtcNow);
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
                    header.Item().Text($"Incident report · {reference}").FontSize(10).FontColor(Colors.Grey.Darken1);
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
                        Row("Priority", ticket.Priority);
                        Row("Severity", ticket.Severity.ToString());
                        Row("Opened (UTC)", Time(ticket.CreatedAt));
                        Row("Closed (UTC)", ticket.ClosedAt.HasValue ? Time(ticket.ClosedAt.Value) : "Not closed");

                        if (sla != null)
                        {
                            Row("Response time", SlaText(sla.Response));
                            Row("Resolution time", SlaText(sla.Resolution));
                        }
                    });

                    content.Item().PaddingTop(10).Text("Summary").FontSize(13).Bold();
                    content.Item().Text(ticket.Report.Summary);

                    if (ticket.Report.Recommendations != null)
                    {
                        content.Item().PaddingTop(10).Text("Recommendations").FontSize(13).Bold();
                        content.Item().Text(ticket.Report.Recommendations);
                    }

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
                                    columns.ConstantColumn(90);
                                });

                                table.Header(row =>
                                {
                                    foreach (var title in new[] { "Alert", "Title", "Severity", "Time (UTC)" })
                                    {
                                        row.Cell().BorderBottom(1).PaddingBottom(3).Text(title).Bold();
                                    }
                                });

                                foreach (var alert in alerts)
                                {
                                    table.Cell().PaddingVertical(2).Text(AuditTargets.AlertReference(alert.Id));
                                    table.Cell().PaddingVertical(2).Text(alert.Title);
                                    table.Cell().PaddingVertical(2).Text(alert.Severity.ToString());
                                    table.Cell().PaddingVertical(2).Text(Time(alert.Timestamp));
                                }
                            });
                        }
                    }

                    content.Item().PaddingTop(10).Text("Timeline").FontSize(13).Bold();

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
                });

                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span($"{reference} · report by {ticket.Report.CreatedByName} on {Time(ticket.Report.CreatedAt)} UTC · page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf();

        await _audit.WriteAsync(new AuditEvent(AuditCategory.Case, AuditActions.CaseReportDownloaded)
        {
            TargetType = AuditTargets.Case,
            TargetId = ticket.Id.ToString(),
            TargetName = reference,
            CustomerId = ticket.CustomerId
        }, cancellationToken);

        return File(pdf, "application/pdf", $"{reference}-report.pdf");
    }

    private static string Time(DateTime value) => value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string SlaText(SlaTimerDto timer)
    {
        var result = timer.Status == SlaStatus.Breached ? "not met" : "met";
        return $"{timer.ElapsedMinutes} of {timer.TargetMinutes} minutes ({result})";
    }
}
