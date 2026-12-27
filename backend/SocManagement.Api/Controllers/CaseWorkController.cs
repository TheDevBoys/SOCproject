using System.Security.Claims;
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

// Het werk binnen één case: taken, sporen (observables), de case chat en bewijsbestanden.
// Eigen controller zodat TicketsController niet te groot wordt. De adressen beginnen
// wel gewoon met api/tickets/{ticketId}, want alles hoort bij één ticket.
[ApiController]
[Authorize]
[Route("api/tickets/{ticketId:int}")]
public class CaseWorkController : ControllerBase
{
    // Maximale grootte van een bewijsbestand: 10 MB.
    private const long MaxEvidenceBytes = 10 * 1024 * 1024;

    private readonly SocDbContext _context;
    private readonly ICustomerScope _customerScope;
    private readonly IAuditService _audit;

    public CaseWorkController(SocDbContext context, ICustomerScope customerScope, IAuditService audit)
    {
        _context = context;
        _customerScope = customerScope;
        _audit = audit;
    }

    // ===== Taken =====

    // GET api/tickets/5/tasks
    [HttpGet("tasks")]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async Task<ActionResult<List<CaseTaskDto>>> GetTasks(int ticketId)
    {
        if (await FindTicketAsync(ticketId) == null)
        {
            return NotFound();
        }

        var tasks = await _context.CaseTasks
            .Where(t => t.TicketId == ticketId)
            // Op volgorde van aanmaken: zo blijft de checklist in de volgorde van het playbook.
            .OrderBy(t => t.CreatedAt)
            .ThenBy(t => t.Id)
            .Select(TaskToDto)
            .ToListAsync();

        return Ok(tasks);
    }

    // POST api/tickets/5/tasks
    [HttpPost("tasks")]
    [Authorize(Policy = Permissions.Tickets.Update)]
    public async Task<ActionResult<CaseTaskDto>> CreateTask(int ticketId, CreateCaseTaskDto dto)
    {
        var ticket = await FindTicketAsync(ticketId);
        if (ticket == null)
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier))
        {
            return Forbid();
        }

        var title = dto.Title.Trim();
        if (title == string.Empty)
        {
            return BadRequest("Enter a task title.");
        }

        if (dto.AssignedUserId.HasValue && !await _customerScope.CanBeAssignedAsync(dto.AssignedUserId.Value, ticket.CustomerId))
        {
            return BadRequest("Assign the task to an active SOC employee with full access to this customer.");
        }

        var now = DateTime.UtcNow;
        var task = new CaseTask
        {
            TicketId = ticketId,
            Title = title,
            AssignedUserId = dto.AssignedUserId,
            DueAt = dto.DueAt?.ToUniversalTime(),
            CreatedAt = now
        };
        _context.CaseTasks.Add(task);

        AddHistory(ticketId, $"Task added: {title}", now);
        await _context.SaveChangesAsync();

        return Ok(await GetTaskDtoAsync(task.Id));
    }

    // PATCH api/tickets/5/tasks/12
    // Vinkt een taak af of zet hem weer open.
    [HttpPatch("tasks/{taskId:int}")]
    [Authorize(Policy = Permissions.Tickets.Update)]
    public async Task<ActionResult<CaseTaskDto>> UpdateTask(int ticketId, int taskId, UpdateCaseTaskDto dto)
    {
        var ticket = await FindTicketAsync(ticketId);
        if (ticket == null)
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier))
        {
            return Forbid();
        }

        // TicketId erbij: een taak van een ander ticket mag je via dit adres niet wijzigen.
        var task = await _context.CaseTasks.FirstOrDefaultAsync(t => t.Id == taskId && t.TicketId == ticketId);
        if (task == null)
        {
            return NotFound();
        }

        if (task.IsDone == dto.IsDone)
        {
            // Niets veranderd: gewoon de huidige stand teruggeven.
            return Ok(await GetTaskDtoAsync(task.Id));
        }

        var now = DateTime.UtcNow;
        task.IsDone = dto.IsDone;
        task.CompletedAt = dto.IsDone ? now : null;
        task.CompletedById = dto.IsDone ? CurrentUserId() : null;

        AddHistory(ticketId, dto.IsDone ? $"Task completed: {task.Title}" : $"Task reopened: {task.Title}", now);
        await _context.SaveChangesAsync();

        return Ok(await GetTaskDtoAsync(task.Id));
    }

    // ===== Sporen (observables) =====

    // GET api/tickets/5/observables
    [HttpGet("observables")]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async Task<ActionResult<List<ObservableDto>>> GetObservables(int ticketId)
    {
        if (await FindTicketAsync(ticketId) == null)
        {
            return NotFound();
        }

        var observables = await _context.Observables
            .Where(o => o.TicketId == ticketId || o.Alert!.TicketId == ticketId)
            .OrderBy(o => o.AlertId != null)
            .ThenBy(o => o.CreatedAt)
            .ThenBy(o => o.Id)
            .Select(o => new ObservableDto
            {
                Id = o.Id,
                Type = o.Type,
                Value = o.Value,
                Verdict = o.Verdict,
                Context = o.AlertId != null ? "From ALR-" + o.AlertId : o.Context,
                CreatedAt = o.CreatedAt,
                CreatedByName = o.CreatedBy != null ? o.CreatedBy.Name : null
            })
            .ToListAsync();

        return Ok(observables.DistinctBy(o => (o.Type, o.Value.ToUpperInvariant())).ToList());
    }

    // POST api/tickets/5/observables
    [HttpPost("observables")]
    [Authorize(Policy = Permissions.Tickets.Update)]
    public async Task<ActionResult<ObservableDto>> CreateObservable(int ticketId, CreateObservableDto dto)
    {
        var ticket = await FindTicketAsync(ticketId);
        if (ticket == null)
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier))
        {
            return Forbid();
        }

        if (!ObservableTypes.All.Contains(dto.Type))
        {
            return BadRequest($"Type must be {string.Join(", ", ObservableTypes.All)}.");
        }

        if (!ObservableVerdicts.All.Contains(dto.Verdict))
        {
            return BadRequest($"Verdict must be {string.Join(", ", ObservableVerdicts.All)}.");
        }

        var value = dto.Value.Trim();
        if (value == string.Empty)
        {
            return BadRequest("Enter a value.");
        }

        var now = DateTime.UtcNow;
        var userId = CurrentUserId();
        var observable = new Observable
        {
            TicketId = ticketId,
            Type = dto.Type,
            Value = value,
            Verdict = dto.Verdict,
            Context = dto.Context.Trim(),
            CreatedAt = now,
            CreatedById = userId
        };
        _context.Observables.Add(observable);

        AddHistory(ticketId, $"Observable added: {dto.Type} {value}", now);
        await _context.SaveChangesAsync();

        var createdByName = await _context.Users.Where(u => u.Id == userId).Select(u => u.Name).FirstAsync();

        return Ok(new ObservableDto
        {
            Id = observable.Id,
            Type = observable.Type,
            Value = observable.Value,
            Verdict = observable.Verdict,
            Context = observable.Context,
            CreatedAt = observable.CreatedAt,
            CreatedByName = createdByName
        });
    }

    // ===== Case chat =====

    // GET api/tickets/5/messages
    // Een klantgebruiker ziet alleen de berichten die voor de klant zichtbaar zijn.
    [HttpGet("messages")]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async Task<ActionResult<List<CaseMessageDto>>> GetMessages(int ticketId)
    {
        if (await FindTicketAsync(ticketId) == null)
        {
            return NotFound();
        }

        var isCustomer = IsCustomerUser();

        var messages = await _context.Communications
            .Where(m => m.TicketId == ticketId && (!isCustomer || !m.IsInternal))
            .OrderBy(m => m.CreatedAt)
            .ThenBy(m => m.Id)
            .Select(MessageToDto)
            .ToListAsync();

        return Ok(messages);
    }

    // POST api/tickets/5/messages
    // Ticket.Read is genoeg voor de klant: die moet kunnen reageren op zijn eigen cases, en schrijft altijd zichtbaar.
    // Een medewerker schrijft namens het SOC, dus voor hem gelden dezelfde regels als bij de andere schrijfacties:
    // ticket.update, volledige toegang tot de klant en het juiste tier. Met ReadOnly kun je meelezen, niet schrijven.
    [HttpPost("messages")]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async Task<ActionResult<CaseMessageDto>> CreateMessage(int ticketId, CreateCaseMessageDto dto)
    {
        var ticket = await FindTicketAsync(ticketId);
        if (ticket == null)
        {
            return NotFound();
        }

        if (!IsCustomerUser() && !(CanUpdateTickets() && await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier)))
        {
            return Forbid();
        }

        var text = dto.Message.Trim();
        if (text == string.Empty)
        {
            return BadRequest("Enter a message.");
        }

        var now = DateTime.UtcNow;
        var message = new Communication
        {
            TicketId = ticketId,
            UserId = CurrentUserId(),
            Message = text,
            IsInternal = !IsCustomerUser() && dto.IsInternal,
            CreatedAt = now
        };
        _context.Communications.Add(message);

        AddHistory(ticketId, message.IsInternal ? "Internal message posted" : "Message to customer posted", now);
        await _context.SaveChangesAsync();

        var result = await _context.Communications
            .Where(m => m.Id == message.Id)
            .Select(MessageToDto)
            .FirstAsync();

        return Ok(result);
    }

    // ===== Bewijsbestanden =====

    // GET api/tickets/5/evidence
    // Alleen de gegevens van de bestanden, niet de inhoud.
    [HttpGet("evidence")]
    [Authorize(Policy = Permissions.Tickets.Read)]
    public async Task<ActionResult<List<EvidenceFileDto>>> GetEvidence(int ticketId)
    {
        if (await FindTicketAsync(ticketId) == null)
        {
            return NotFound();
        }

        var files = await _context.EvidenceFiles
            .Where(e => e.TicketId == ticketId)
            .OrderByDescending(e => e.UploadedAt)
            .Select(EvidenceToDto)
            .ToListAsync();

        return Ok(files);
    }

    // POST api/tickets/5/evidence  (multipart/form-data: file + retentionDays)
    // RequestSizeLimit: iets ruimer dan 10 MB, omdat het formulier zelf ook een paar bytes is.
    [HttpPost("evidence")]
    [Authorize(Policy = Permissions.Tickets.Update)]
    [RequestSizeLimit(MaxEvidenceBytes + 1024 * 1024)]
    public async Task<ActionResult<EvidenceFileDto>> UploadEvidence(int ticketId, [FromForm] UploadEvidenceDto dto)
    {
        var ticket = await FindTicketAsync(ticketId);
        if (ticket == null)
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyTicketAsync(User, ticket.CustomerId, ticket.Tier))
        {
            return Forbid();
        }

        if (dto.File == null || dto.File.Length == 0)
        {
            return BadRequest("Choose a file to upload.");
        }

        if (dto.File.Length > MaxEvidenceBytes)
        {
            return BadRequest("The file is larger than 10 MB.");
        }

        if (dto.RetentionDays is not (30 or 90))
        {
            return BadRequest("Retention must be 30 or 90 days.");
        }

        // Path.GetFileName haalt eventuele mapnamen weg ("../../x.txt" wordt "x.txt").
        var fileName = new string(Path.GetFileName(dto.File.FileName.Replace('\\', '/'))
            .Where(c => !char.IsControl(c) && c is not ('"' or '<' or '>' or '|' or '*' or '?' or ':'))
            .ToArray()).Trim();
        if (fileName.Length == 0)
        {
            fileName = "evidence";
        }
        if (fileName.Length > 255)
        {
            fileName = fileName[^255..];
        }

        // Inhoud in het geheugen lezen en als bytes opslaan.
        using var stream = new MemoryStream();
        await dto.File.CopyToAsync(stream);

        var now = DateTime.UtcNow;
        var file = await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaction = await _context.Database.BeginTransactionAsync();

            var evidenceFile = new EvidenceFile
            {
                TicketId = ticketId,
                FileName = fileName,
                ContentType = string.IsNullOrWhiteSpace(dto.File.ContentType) || dto.File.ContentType.Length > 100
                    ? "application/octet-stream"
                    : dto.File.ContentType,
                SizeBytes = dto.File.Length,
                Content = stream.ToArray(),
                RetentionDays = dto.RetentionDays,
                IsSensitive = dto.IsSensitive,
                UploadedAt = now,
                UploadedById = CurrentUserId()
            };
            _context.EvidenceFiles.Add(evidenceFile);

            AddHistory(ticketId, $"Evidence uploaded: {fileName}", now);
            await _context.SaveChangesAsync();
            await _audit.AddAsync(EvidenceEvent(AuditActions.EvidenceUploaded, evidenceFile.Id, ticketId, fileName, ticket.CustomerId) with
            {
                Details = dto.IsSensitive ? "Marked as sensitive" : null
            });
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();
            return evidenceFile;
        });

        var result = await _context.EvidenceFiles
            .Where(e => e.Id == file.Id)
            .Select(EvidenceToDto)
            .FirstAsync();

        return Ok(result);
    }

    // GET api/tickets/5/evidence/3/download
    // Elke download komt in de audit log (eis uit de retentie- en bewijsregels).
    [HttpGet("evidence/{fileId:int}/download")]
    [Authorize(Policy = Permissions.Evidence.Download)]
    public async Task<IActionResult> DownloadEvidence(int ticketId, int fileId)
    {
        var ticket = await FindTicketAsync(ticketId);
        if (ticket == null)
        {
            return NotFound();
        }

        if (!await _customerScope.CanModifyAsync(User, ticket.CustomerId))
        {
            return Forbid();
        }

        var file = await _context.EvidenceFiles
            .AsNoTracking()
            .Where(e => e.Id == fileId && e.TicketId == ticketId)
            .Select(e => new { e.Id, e.FileName, e.IsSensitive })
            .FirstOrDefaultAsync();
        if (file == null)
        {
            return NotFound();
        }

        if (file.IsSensitive && !CanDownloadSensitiveEvidence())
        {
            await _audit.WriteAsync(EvidenceEvent(AuditActions.EvidenceDownloadDenied, file.Id, ticketId, file.FileName, ticket.CustomerId) with
            {
                Success = false,
                Details = "Sensitive file"
            });
            return Forbid();
        }

        var content = await _context.EvidenceFiles.Where(e => e.Id == file.Id).Select(e => e.Content).FirstOrDefaultAsync();
        if (content == null)
        {
            return NotFound();
        }

        await _audit.AddAsync(EvidenceEvent(AuditActions.EvidenceDownloaded, file.Id, ticketId, file.FileName, ticket.CustomerId));
        await _context.SaveChangesAsync();

        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";

        // File(...) stuurt de bytes terug als download met de oorspronkelijke bestandsnaam.
        return File(content, "application/octet-stream", file.FileName);
    }

    // ===== Hulpfuncties =====

    // Het ticket, als het bestaat én de gebruiker toegang heeft tot de klant. Anders null (= 404).
    private async Task<Ticket?> FindTicketAsync(int ticketId)
    {
        var ticket = await _context.Tickets.FirstOrDefaultAsync(t => t.Id == ticketId);

        if (ticket == null || !await _customerScope.CanAccessAsync(User, ticket.CustomerId))
        {
            return null;
        }

        return ticket;
    }

    private Guid CurrentUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private bool CanUpdateTickets() =>
        Permissions.IsSuperuser(User) || User.HasClaim(Permissions.ClaimType, Permissions.Tickets.Update);

    private bool CanDownloadSensitiveEvidence() =>
        Permissions.IsSuperuser(User) || User.HasClaim(Permissions.ClaimType, Permissions.Evidence.DownloadSensitive);

    private bool IsCustomerUser() => User.HasClaim(Permissions.RoleClaimType, nameof(UserRole.Customer));

    private static AuditEvent EvidenceEvent(string action, int fileId, int ticketId, string fileName, int customerId) =>
        new(AuditCategory.Evidence, action)
        {
            TargetType = AuditTargets.Evidence,
            TargetId = fileId.ToString(),
            TargetName = $"{CaseReference(ticketId)} / {fileName}",
            CustomerId = customerId
        };

    // Zelfde notatie als de frontend: CASE-0004.
    private static string CaseReference(int ticketId) => $"CASE-{ticketId:D4}";

    // Een regel in de geschiedenis (timeline) van de case. Opslaan doet de aanroeper.
    private void AddHistory(int ticketId, string action, DateTime at)
    {
        _context.TicketHistories.Add(new TicketHistory
        {
            TicketId = ticketId,
            UserId = CurrentUserId(),
            Action = action,
            Timestamp = at
        });
    }

    private async Task<CaseTaskDto> GetTaskDtoAsync(int taskId) =>
        await _context.CaseTasks.Where(t => t.Id == taskId).Select(TaskToDto).FirstAsync();

    private static readonly System.Linq.Expressions.Expression<Func<CaseTask, CaseTaskDto>> TaskToDto = t => new CaseTaskDto
    {
        Id = t.Id,
        Title = t.Title,
        IsDone = t.IsDone,
        DueAt = t.DueAt,
        CreatedAt = t.CreatedAt,
        CompletedAt = t.CompletedAt,
        CompletedByName = t.CompletedBy != null ? t.CompletedBy.Name : null,
        AssignedUserId = t.AssignedUserId,
        AssignedUserName = t.AssignedUser != null ? t.AssignedUser.Name : null,
        AssignedUserRole = t.AssignedUser != null ? t.AssignedUser.AccessRole.Key : null
    };

    private static readonly System.Linq.Expressions.Expression<Func<Communication, CaseMessageDto>> MessageToDto = m => new CaseMessageDto
    {
        Id = m.Id,
        Message = m.Message,
        CreatedAt = m.CreatedAt,
        IsInternal = m.IsInternal,
        UserId = m.UserId,
        UserName = m.User.Name,
        UserRole = m.User.AccessRole.Key
    };

    private static readonly System.Linq.Expressions.Expression<Func<EvidenceFile, EvidenceFileDto>> EvidenceToDto = e => new EvidenceFileDto
    {
        Id = e.Id,
        FileName = e.FileName,
        ContentType = e.ContentType,
        SizeBytes = e.SizeBytes,
        RetentionDays = e.RetentionDays,
        IsSensitive = e.IsSensitive,
        UploadedAt = e.UploadedAt,
        UploadedByName = e.UploadedBy.Name
    };
}
