using Microsoft.AspNetCore.Http;

namespace SocManagement.Api.DTOs;

// Wat de client stuurt bij het uploaden van een bewijsbestand (multipart/form-data).
public class UploadEvidenceDto
{
    // Het bestand zelf. IFormFile = een geüpload bestand in ASP.NET.
    public IFormFile? File { get; set; }

    // Bewaartermijn: 30 of 90 dagen.
    public int RetentionDays { get; set; } = 90;

    public bool IsSensitive { get; set; }
}
