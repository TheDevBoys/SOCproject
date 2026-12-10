using System.Security.Claims;
using SocManagement.Api.DTOs;

namespace SocManagement.Api.Services;

public interface IReportsService
{
    Task<ReportsDto?> GetReportAsync(ClaimsPrincipal user, ReportFilterDto filter, CancellationToken cancellationToken = default);
}
