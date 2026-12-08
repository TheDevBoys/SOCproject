namespace SocManagement.Api.Enums;

// Hoeveel een medewerker van een klant mag doen.
// "Geen toegang" is geen waarde: dan bestaat er simpelweg geen TenantAccess-rij.
public enum AccessLevel
{
    ReadOnly,
    FullAccess
}
