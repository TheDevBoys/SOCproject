namespace SocManagement.Api.DTOs;

// Maximale lengte van een zoekterm. Een langere term past niet in de SQL-parameter
// (die krijgt de lengte van de kolom) en gaf een 500 "String or binary data would be truncated".
public static class SearchLimits
{
    public const int MaxLength = 200;
    public const string TooLongMessage = "Search text can be at most 200 characters.";
}
