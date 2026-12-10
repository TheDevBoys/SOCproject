using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs;
using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.Controllers;

// SLA-instellingen per klantorganisatie ("Aanpassen per klantorganisatie" in de standaard-SLA).
// GET  api/customers/5/sla  = bekijken  (recht customer.read)
// PUT  api/customers/5/sla  = wijzigen  (recht sla.manage)
[ApiController]
[Authorize]
[Route("api/customers/{customerId:int}/sla")]
public class CustomerSlaController : ControllerBase
{
    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;
    private readonly ISlaService _slaService;
    private readonly ILogger<CustomerSlaController> _logger;

    public CustomerSlaController(SocDbContext context, ICustomerScope customerScope, ISlaService slaService,
        ILogger<CustomerSlaController> logger)
    {
        _context = context;
        _customerScope = customerScope;
        _slaService = slaService;
        _logger = logger;
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Customers.Read)]
    public async Task<ActionResult<CustomerSlaSettingsDto>> GetSettings(int customerId)
    {
        // Bestaat niet, of je hebt geen toegang tot deze klant: allebei 404.
        if (!await CanSeeCustomerAsync(customerId))
        {
            return NotFound();
        }

        var settings = await _slaService.GetSettingsAsync(customerId);

        // Komt het object niet uit de database (EF volgt het niet)? Dan zijn het de standaardwaarden.
        var isDefault = _context.Entry(settings).State == EntityState.Detached;
        return Ok(ToDto(settings, isDefault));
    }

    [HttpPut]
    [Authorize(Policy = Permissions.Sla.Manage)]
    public async Task<ActionResult<CustomerSlaSettingsDto>> UpdateSettings(int customerId, UpdateCustomerSlaSettingsDto dto)
    {
        if (!await CanSeeCustomerAsync(customerId))
        {
            return NotFound();
        }

        var error = Validate(dto);
        if (error != null)
        {
            return BadRequest(new { message = error });
        }

        var settings = await _context.CustomerSlaSettings
            .Include(s => s.Targets)
            .FirstOrDefaultAsync(s => s.CustomerId == customerId);

        // De oude waarden, voor de log. Nog niets opgeslagen? Dan was het de standaard-SLA.
        var before = ToDto(settings ?? SlaDefaults.For(customerId), isDefault: settings == null);

        if (settings == null)
        {
            settings = new CustomerSlaSettings { CustomerId = customerId };
            _context.CustomerSlaSettings.Add(settings);
        }

        settings.BusinessDays = dto.BusinessDays.Distinct().OrderBy(day => day).ToList();
        settings.BusinessHoursStart = dto.BusinessHoursStart;
        settings.BusinessHoursEnd = dto.BusinessHoursEnd;
        settings.WarningThresholdPercent = dto.WarningThresholdPercent;

        // Bestaande termijn bijwerken, of een nieuwe toevoegen. Niet alles weggooien en opnieuw
        // aanmaken: dan ziet EF twee objecten met dezelfde sleutel (klant + prioriteit).
        foreach (var targetDto in dto.Targets)
        {
            var target = settings.Targets.FirstOrDefault(t => t.Priority == targetDto.Priority);
            if (target == null)
            {
                target = new SlaTarget { CustomerId = customerId, Priority = targetDto.Priority };
                settings.Targets.Add(target);
            }

            target.ResponseMinutes = targetDto.ResponseMinutes;
            target.ResolutionMinutes = targetDto.ResolutionMinutes;
            target.Clock = targetDto.Clock;
            target.NormPercent = targetDto.NormPercent;
        }

        await _context.SaveChangesAsync();

        var after = ToDto(settings, isDefault: false);

        // Volgens de standaard-SLA komt iedere wijziging in de auditlog, met oude en nieuwe waarde.
        // Er is nog geen auditlog-tabel; tot die er is, schrijven we het naar de serverlog.
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        _logger.LogInformation(
            "SLA settings of customer {CustomerId} changed by user {UserId}. Old: {Old} New: {New}",
            customerId, userId, JsonSerializer.Serialize(before), JsonSerializer.Serialize(after));

        return Ok(after);
    }

    private async Task<bool> CanSeeCustomerAsync(int customerId) =>
        await _context.Customers.AnyAsync(c => c.Id == customerId)
        && await _customerScope.CanAccessAsync(User, customerId);

    // Controles die niet met [Range] kunnen. null = alles klopt.
    private static string? Validate(UpdateCustomerSlaSettingsDto dto)
    {
        if (dto.BusinessDays.Count == 0)
        {
            return "Select at least one business day.";
        }

        if (dto.BusinessDays.Any(day => !Enum.IsDefined(day)))
        {
            return "Business days contain an unknown day.";
        }

        if (dto.BusinessHoursStart >= dto.BusinessHoursEnd)
        {
            return "Business hours must end after they start.";
        }

        var priorities = dto.Targets.Select(t => t.Priority).ToList();
        if (priorities.Count != 4 || priorities.Distinct().Count() != 4 || priorities.Any(p => !Enum.IsDefined(p)))
        {
            return "Enter SLA times for each priority: Critical, High, Medium and Low.";
        }

        foreach (var target in dto.Targets)
        {
            if (!Enum.IsDefined(target.Clock))
            {
                return $"Choose a clock for priority {target.Priority}.";
            }

            if (target.ResolutionMinutes < target.ResponseMinutes)
            {
                return $"For priority {target.Priority}, the resolution time cannot be shorter than the response time.";
            }
        }

        return null;
    }

    private static CustomerSlaSettingsDto ToDto(CustomerSlaSettings settings, bool isDefault) => new()
    {
        CustomerId = settings.CustomerId,
        IsDefault = isDefault,
        BusinessDays = settings.BusinessDays.OrderBy(day => day).ToList(),
        BusinessHoursStart = settings.BusinessHoursStart,
        BusinessHoursEnd = settings.BusinessHoursEnd,
        WarningThresholdPercent = settings.WarningThresholdPercent,
        Targets = settings.Targets
            .OrderByDescending(t => t.Priority)
            .Select(t => new SlaTargetDto
            {
                Priority = t.Priority,
                ResponseMinutes = t.ResponseMinutes,
                ResolutionMinutes = t.ResolutionMinutes,
                Clock = t.Clock,
                NormPercent = t.NormPercent
            })
            .ToList()
    };
}
