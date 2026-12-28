using SocManagement.Api.DTOs.Auth;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public interface ISessionService
{
    Task<UserSession> CreateAsync(Guid userId, string? userAgent, string? ipAddress, string? country, DateTime createdAt, DateTime expiresAt);

    Task<bool> ValidateAsync(Guid sessionId, Guid userId, DateTime? renewedExpiresAt, CancellationToken cancellationToken = default);

    Task<List<UserSessionDto>> GetActiveSessionsAsync(Guid userId, Guid currentSessionId, CancellationToken cancellationToken = default);

    Task<bool> RevokeAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default);

    Task<int> RevokeOthersAsync(Guid userId, Guid currentSessionId, CancellationToken cancellationToken = default);

    Task<int> RevokeAllAsync(Guid userId, CancellationToken cancellationToken = default);
}
