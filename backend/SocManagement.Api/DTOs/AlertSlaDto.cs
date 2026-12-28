using SocManagement.Api.Models;

namespace SocManagement.Api.DTOs;

public class AlertSlaDto
{
    public TicketPriority Priority { get; set; }
    public SlaClock Clock { get; set; }
    public int WarningThresholdPercent { get; set; }
    public SlaTimerDto Response { get; set; } = new();
}
