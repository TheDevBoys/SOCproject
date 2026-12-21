using System.ComponentModel.DataAnnotations.Schema; // nodig voor [ForeignKey]

namespace SocManagement.Api.Models;

public class Ticket
{
    public int Id { get; set; } 
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty; 
    public string Status { get; set; } = string.Empty;
    public Severity Severity { get; set; }
    public string Priority { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    public int CustomerId { get; set; }
    public Customer Customer {get; set;} = null!; 

    public Guid? AssignedUserId { get; set; } 
    public User? AssignedUser { get; set; } 
    // Op welk niveau (tier) het ticket ligt: 1, 2 of 3. De prioriteit bepaalt waar het begint (zie TicketTiers).
    public int Tier { get; set; } = 1;

    // Wie het ticket als laatste heeft geëscaleerd. Leeg als het nooit is geëscaleerd.
    public Guid? EscalatedByUserId { get; set; }

    // [ForeignKey] vertelt EF welk veld bij deze navigation property hoort.
    // Zonder dit zoekt EF op naam naar "EscalatedById" en maakt hij een extra kolom aan.
    [ForeignKey(nameof(EscalatedByUserId))]
    public User? EscalatedBy { get; set; }

    public int? RetentionPolicyId { get; set; }
    public RetentionPolicy? RetentionPolicy { get; set; }


    public SLA? Sla { get; set; }

    public IncidentReport? Report { get; set; }

    public List<Communication> Communications {get; set;} = new(); 
    public List<TicketHistory> History {get; set;} = new(); 
    public List<Alert> Alerts {get; set;} = new();
    // Checklist, sporen en bewijsbestanden van de case (case-detailpagina).
    public List<CaseTask> Tasks { get; set; } = new();
    public List<Observable> Observables { get; set; } = new();
    public List<EvidenceFile> Evidence { get; set; } = new();

    // Legal hold: zolang dit gevuld is, verwijdert de bewaartermijn niets van deze case.
    public string? LegalHoldReason { get; set; }
    public DateTime? LegalHoldSince { get; set; }
}
