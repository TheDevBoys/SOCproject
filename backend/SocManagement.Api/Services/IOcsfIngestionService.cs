using System.Text.Json;
using SocManagement.Api.DTOs.Alerts;

namespace SocManagement.Api.Services;

public interface IOcsfIngestionService
{
    Task<OcsfIngestionResultDto> IngestAsync(int customerId, JsonElement payload, CancellationToken cancellationToken = default);
}

public class OcsfConflictException : Exception
{
    public OcsfConflictException() : base("Another request ingested the same events at the same time. Retry the request.")
    {
    }
}
