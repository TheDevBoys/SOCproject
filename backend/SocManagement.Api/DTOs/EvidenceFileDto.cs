namespace SocManagement.Api.DTOs;

// Gegevens van een bewijsbestand, zonder de inhoud (die haal je op via de download-route).
public class EvidenceFileDto
{
    public int Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public int RetentionDays { get; set; }
    public bool IsSensitive { get; set; }
    public DateTime UploadedAt { get; set; }
    public string UploadedByName { get; set; } = string.Empty;
}
