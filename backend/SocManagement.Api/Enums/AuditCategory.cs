namespace SocManagement.Api.Enums;

// Soort actie in de audit log; voedt het filter "Action type" op de audit-log-pagina.
public enum AuditCategory
{
    Authentication,
    UserManagement,
    CustomerAccess,
    Case,
    Alert,
    Evidence,
    Report,
    AuditLog,
    // Klant aangemaakt of gewijzigd.
    Customer,
    RoleManagement,
    Retention
}
