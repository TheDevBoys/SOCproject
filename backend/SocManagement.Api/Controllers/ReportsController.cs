using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using SocManagement.Api.Auth;
using SocManagement.Api.DTOs;
using SocManagement.Api.Enums;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/reports")]
public class ReportsController : ControllerBase
{
    private readonly IReportsService _reportsService;
    private readonly ICustomerScope _customerScope;
    private readonly IAuditService _audit;
    private readonly SocDbContext _context;

    public ReportsController(IReportsService reportsService, ICustomerScope customerScope, IAuditService audit, SocDbContext context)
    {
        _reportsService = reportsService;
        _customerScope = customerScope;
        _audit = audit;
        _context = context;
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Reports.Read)]
    public async Task<ActionResult<ReportsDto>> GetReport([FromQuery] ReportFilterDto filter, CancellationToken cancellationToken)
    {
        if (!ReportFilterDto.AllowedPeriods.Contains(filter.Period))
        {
            return BadRequest("Period must be 7, 30 or 90 days.");
        }

        if (filter.CustomerId is <= 0)
        {
            return BadRequest("Customer id must be a positive number.");
        }

        var report = await _reportsService.GetReportAsync(User, filter, cancellationToken);

        if (report == null)
        {
            return NotFound();
        }

        return Ok(report);
    }

    [HttpPost("export-requests")]
    [Authorize(Policy = Permissions.Reports.Read)]
    public async Task<IActionResult> RecordExportRequest([FromBody] ReportFilterDto filter, CancellationToken cancellationToken)
    {
        if (!ReportFilterDto.AllowedPeriods.Contains(filter.Period))
        {
            return BadRequest("The report filters are not valid.");
        }

        if (filter.CustomerId is int customerId &&
            (customerId <= 0 || !await _customerScope.CanAccessAsync(User, customerId) ||
             !await _context.Customers.AnyAsync(c => c.Id == customerId, cancellationToken)))
        {
            return NotFound();
        }

        await _audit.WriteAsync(new AuditEvent(AuditCategory.Report, AuditActions.ReportExportRequested)
        {
            TargetType = "Report",
            TargetName = $"SOC report, last {filter.Period} days",
            CustomerId = filter.CustomerId,
            Details = "PDF export opened in the browser print dialog; completion is not observable."
        }, cancellationToken);

        return NoContent();
    }
}
