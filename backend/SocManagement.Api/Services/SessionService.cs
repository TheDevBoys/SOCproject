using Microsoft.EntityFrameworkCore;
using MyCSharp.HttpUserAgentParser;
using SocManagement.Api.Data;
using SocManagement.Api.DTOs.Auth;
using SocManagement.Api.Models;

namespace SocManagement.Api.Services;

public class SessionService : ISessionService
{
    public const int MaxUserAgentLength = 512;
    private const string Unknown = "Unknown";
    private static readonly TimeSpan ActivityInterval = TimeSpan.FromMinutes(5);

    private readonly SocDbContext _context;

    public SessionService(SocDbContext context)
    {
        _context = context;
    }

    public async Task<UserSession> CreateAsync(Guid userId, string? userAgent, string? ipAddress, string? country, DateTime createdAt, DateTime expiresAt)
    {
        var agent = Truncate(userAgent?.Trim() ?? string.Empty, MaxUserAgentLength);
        var info = HttpUserAgentParser.Parse(agent);

        var session = new UserSession
        {
            UserId = userId,
            UserAgent = agent,
            DeviceType = DeviceTypeOf(info, agent),
            OperatingSystem = OperatingSystemOf(info),
            Browser = BrowserOf(info),
            DeviceModel = DeviceModelOf(info),
            IpAddress = ipAddress is { Length: <= 45 } ? ipAddress : null,
            Country = country,
            CreatedAt = createdAt,
            LastActiveAt = createdAt,
            ExpiresAt = expiresAt
        };

        _context.UserSessions.Add(session);
        await _context.SaveChangesAsync();

        return session;
    }

    public async Task<bool> ValidateAsync(Guid sessionId, Guid userId, DateTime? renewedExpiresAt, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var session = await _context.UserSessions.AsNoTracking()
            .Where(s => s.Id == sessionId && s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .Select(s => new { s.LastActiveAt, s.ExpiresAt })
            .SingleOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            return false;
        }

        var active = _context.UserSessions
            .Where(s => s.Id == sessionId && s.RevokedAt == null && s.ExpiresAt > now);

        if (renewedExpiresAt > session.ExpiresAt)
        {
            var renewed = await active.ExecuteUpdateAsync(set => set
                .SetProperty(s => s.LastActiveAt, now)
                .SetProperty(s => s.ExpiresAt, renewedExpiresAt.Value), cancellationToken);

            return renewed == 1;
        }

        var activityThreshold = now - ActivityInterval;

        if (session.LastActiveAt <= activityThreshold)
        {
            await active
                .Where(s => s.LastActiveAt <= activityThreshold)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastActiveAt, now), cancellationToken);
        }

        return true;
    }

    public Task<List<UserSessionDto>> GetActiveSessionsAsync(Guid userId, Guid currentSessionId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        return _context.UserSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.Id == currentSessionId)
            .ThenByDescending(s => s.LastActiveAt)
            .Select(s => new UserSessionDto
            {
                Id = s.Id,
                DeviceType = s.DeviceType,
                OperatingSystem = s.OperatingSystem,
                Browser = s.Browser,
                DeviceModel = s.DeviceModel,
                Country = s.Country,
                CreatedAt = DateTime.SpecifyKind(s.CreatedAt, DateTimeKind.Utc),
                LastActiveAt = DateTime.SpecifyKind(s.LastActiveAt, DateTimeKind.Utc),
                IsCurrent = s.Id == currentSessionId
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> RevokeAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var revoked = await _context.UserSessions
            .Where(s => s.Id == sessionId && s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now), cancellationToken);

        return revoked == 1;
    }

    public Task<int> RevokeOthersAsync(Guid userId, Guid currentSessionId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        return _context.UserSessions
            .Where(s => s.UserId == userId && s.Id != currentSessionId && s.RevokedAt == null && s.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now), cancellationToken);
    }

    public Task<int> RevokeAllAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        return _context.UserSessions
            .Where(s => s.UserId == userId && s.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now), cancellationToken);
    }

    private static string DeviceTypeOf(HttpUserAgentInformation info, string agent)
    {
        if (info.Type != HttpUserAgentType.Browser)
        {
            return Unknown;
        }

        if (info.MobileDeviceType is { } mobile)
        {
            if (mobile.Contains("iPad", StringComparison.Ordinal))
            {
                return "Tablet";
            }

            if (info.Platform?.PlatformType == HttpUserAgentPlatformType.Android &&
                !agent.Contains("Mobile", StringComparison.Ordinal))
            {
                return "Tablet";
            }

            return "Mobile";
        }

        return info.Platform?.PlatformType switch
        {
            HttpUserAgentPlatformType.Windows or
            HttpUserAgentPlatformType.MacOS or
            HttpUserAgentPlatformType.Linux or
            HttpUserAgentPlatformType.ChromeOS => "Desktop",
            _ => Unknown
        };
    }

    private static string OperatingSystemOf(HttpUserAgentInformation info) =>
        info.Platform?.PlatformType switch
        {
            HttpUserAgentPlatformType.Windows => "Windows",
            HttpUserAgentPlatformType.MacOS => "macOS",
            HttpUserAgentPlatformType.Linux => "Linux",
            HttpUserAgentPlatformType.Android => "Android",
            HttpUserAgentPlatformType.IOS => "iOS",
            HttpUserAgentPlatformType.ChromeOS => "ChromeOS",
            _ => Unknown
        };

    private static string BrowserOf(HttpUserAgentInformation info) =>
        info.Type == HttpUserAgentType.Browser && !string.IsNullOrEmpty(info.Name)
            ? Truncate(info.Name, 50)
            : Unknown;

    private static string? DeviceModelOf(HttpUserAgentInformation info) =>
        info.MobileDeviceType switch
        {
            "Apple iPhone" => "iPhone",
            "Apple iPad" => "iPad",
            _ => null
        };

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
