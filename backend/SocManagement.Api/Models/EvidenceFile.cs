namespace SocManagement.Api.Models;

// Een bestand dat als bewijs bij een case is geüpload, bijvoorbeeld een logexport of een e-mail.
public class EvidenceFile
{
    public int Id { get; set; }

    public string FileName { get; set; } = string.Empty;

    // Soort bestand, bijvoorbeeld "application/json". Nodig bij het downloaden.
    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    // De inhoud van het bestand. Klein houden: de upload is beperkt tot 10 MB.
    public byte[] Content { get; set; } = [];

    // Bewaartermijn van dit bestand: 30 of 90 dagen (retention label).
    public int RetentionDays { get; set; } = 90;

    public bool IsSensitive { get; set; }

    public DateTime UploadedAt { get; set; }

    public Guid UploadedById { get; set; }
    public User UploadedBy { get; set; } = null!;

    public int TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;
}
