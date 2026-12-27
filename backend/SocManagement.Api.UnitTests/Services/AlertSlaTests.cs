using SocManagement.Api.Models;
using SocManagement.Api.Services;

namespace SocManagement.Api.UnitTests.Services;

public class AlertSlaTests
{
    private static readonly DateTime Received = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0, SlaStatus.OnTrack)]
    [InlineData(22, SlaStatus.OnTrack)]
    [InlineData(23, SlaStatus.AtRisk)]
    [InlineData(30, SlaStatus.Breached)]
    public void OpenAlert_RunsFromArrival(int minutes, SlaStatus expected)
    {
        var sla = SlaTimers.EvaluateAlert(Received, null, Severity.High, SlaDefaults.For(1), Received.AddMinutes(minutes));

        Assert.Equal((expected, true, 30), (sla.Response.Status, sla.Response.IsRunning, sla.Response.TargetMinutes));
        Assert.Equal(30 - minutes, sla.Response.RemainingMinutes);
    }

    [Theory]
    [InlineData(20, SlaStatus.Met)]
    [InlineData(31, SlaStatus.Breached)]
    public void ClosedAlert_KeepsTheResultOfTheClosingTime(int minutes, SlaStatus expected)
    {
        var closed = Received.AddMinutes(minutes);

        var sla = SlaTimers.EvaluateAlert(Received, closed, Severity.High, SlaDefaults.For(1), Received.AddDays(3));

        Assert.Equal((expected, false, minutes), (sla.Response.Status, sla.Response.IsRunning, sla.Response.ElapsedMinutes));
        Assert.Equal(closed, sla.Response.StoppedAt);
    }

    [Fact]
    public void LowerSeverity_CountsBusinessHoursOnly()
    {
        var fridayAfternoon = new DateTime(2026, 12, 18, 16, 0, 0, DateTimeKind.Utc);

        var sla = SlaTimers.EvaluateAlert(fridayAfternoon, null, Severity.Medium, SlaDefaults.For(1), fridayAfternoon.AddDays(2));

        Assert.Equal((SlaStatus.OnTrack, 60), (sla.Response.Status, sla.Response.ElapsedMinutes));
    }
}
