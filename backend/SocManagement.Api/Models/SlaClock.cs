namespace SocManagement.Api.Models;

// Welke klok een SLA-termijn gebruikt.
public enum SlaClock
{
    // De timer loopt altijd door: ook 's nachts, in het weekend en op feestdagen.
    TwentyFourSeven,

    // De timer loopt alleen tijdens kantoortijden (Nederlandse tijd), niet op nationale feestdagen.
    BusinessHours
}

// De SLA-status van een timer, zoals het systeem die laat zien.
public enum SlaStatus
{
    // Op schema.
    OnTrack,

    // Dreigt te verlopen: de waarschuwingsdrempel (standaard 75%) is bereikt.
    AtRisk,

    // Overschreden: 100% van de termijn is voorbij.
    Breached,

    // Gepauzeerd: het ticket wacht op de klant.
    Paused,

    // De timer is gestopt binnen de termijn: gehaald.
    Met
}
