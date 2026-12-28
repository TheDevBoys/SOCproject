namespace SocManagement.Api.Auth;

public static class AuditActions
{
    public const string LoginSuccessful = "Login successful";
    public const string LoginFailed = "Login failed";
    public const string Logout = "Logout";
    public const string AccountLocked = "Account locked";
    public const string MfaConfigured = "MFA configured";
    public const string MfaVerificationFailed = "MFA verification failed";
    public const string MfaReset = "MFA reset";
    public const string MfaResetDenied = "MFA reset denied";
    public const string PasswordChanged = "Password changed";
    public const string PasswordChangeFailed = "Password change failed";
    public const string PasswordResetRequested = "Password reset requested";
    public const string PasswordResetCompleted = "Password reset completed";
    public const string PasswordResetFailed = "Password reset failed";
    public const string SessionRevoked = "Session revoked";
    public const string OtherSessionsRevoked = "Other sessions revoked";

    public const string UserInvited = "User invited";
    public const string UserCreated = "User created";
    public const string UserUpdated = "User updated";
    public const string UserActivated = "User activated";
    public const string UserDeactivated = "User deactivated";
    public const string UserDeleted = "User deleted";
    public const string InvitationAccepted = "Invitation accepted";

    public const string RoleCreated = "Role created";
    public const string RoleDeleted = "Role deleted";
    public const string RoleRenamed = "Role renamed";
    public const string RoleAssigned = "Role assigned";
    public const string PermissionsChanged = "Permissions changed";
    public const string DirectPermissionsChanged = "Direct permissions changed";

    public const string CustomerCreated = "Customer created";
    public const string CustomerUpdated = "Customer updated";
    public const string CustomerDeactivated = "Customer deactivated";
    public const string CustomerAccessGranted = "Customer access granted";
    public const string CustomerAccessRevoked = "Customer access revoked";
    public const string AccessRequestSubmitted = "Access request submitted";
    public const string AccessRequestApproved = "Access request approved";
    public const string AccessRequestRejected = "Access request rejected";
    public const string SlaSettingsChanged = "SLA settings changed";

    public const string CaseCreated = "Created a new case";
    public const string CaseAssigned = "Case assigned";
    public const string CaseAssignmentRemoved = "Case assignment removed";
    public const string CaseEscalated = "Case escalated";
    public const string CaseHandedOver = "Case handed over";
    public const string CaseClosed = "Case closed";
    public const string CaseStatusChanged = "Case status changed";
    public const string CasesExported = "Cases exported";
    public const string CaseExported = "Case exported";
    public const string CaseReportCreated = "Case report created";
    public const string CaseReportDownloaded = "Case report downloaded";

    public const string AlertPromoted = "Alert promoted to case";
    public const string AlertLinked = "Alert linked to case";
    public const string AlertFalsePositive = "Alert closed as false positive";
    public const string AlertAssigned = "Alert assigned";
    public const string AlertAssignmentRemoved = "Alert assignment removed";
    public const string AlertsIngested = "OCSF alerts ingested";

    public const string EvidenceUploaded = "Evidence uploaded";
    public const string EvidenceDownloaded = "Evidence downloaded";
    public const string EvidenceDownloadDenied = "Evidence download denied";

    public const string LegalHoldSet = "Legal hold set";
    public const string LegalHoldLifted = "Legal hold lifted";
    public const string RetentionCleanupCompleted = "Retention cleanup completed";
    public const string RetentionCleanupFailed = "Retention cleanup failed";

    public const string AuditLogExported = "Audit log exported";
    public const string ReportExportRequested = "Report export requested";
}
