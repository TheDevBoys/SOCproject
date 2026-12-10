using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocManagement.Api.Auth;
using SocManagement.Api.DTOs;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/reports")]
public class ReportsController : ControllerBase
{
    private readonly IReportsService _reportsService;

    public ReportsController(IReportsService reportsService)
    {
        _reportsService = reportsService;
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
}
