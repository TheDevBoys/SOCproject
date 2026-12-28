namespace SocManagement.Api.Enums;

// Wat er met data gebeurt als de bewaartermijn verstreken is.
public enum ExpiryAction
{
    Delete,
    DeleteWithCase,
    Archive,
    Keep
}
