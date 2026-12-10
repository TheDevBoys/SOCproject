namespace SocManagement.Api.Enums;

// Hoe de data van een klant gescheiden is van die van andere klanten.
// Namen moeten exact gelijk zijn aan het type DataIsolation in frontend/src/types/customer.ts.
public enum DataIsolation
{
    SharedRowLevelSecurity,
    OwnSchema,
    OwnDatabase
}
