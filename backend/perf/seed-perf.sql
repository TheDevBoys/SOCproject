-- Testdata voor de performancetest (#92). ALLEEN draaien op een lokale testdatabase, nooit op Azure.
-- Vereist: de API is één keer in Development gestart tegen deze database (DevDataSeeder heeft dan
-- rollen, klanten en de mock-gebruikers aangemaakt, met het wachtwoord uit DevSeed:Password).
--
-- Maakt aan:
--   50 gebruikers perf01..perf50@soc.example (Tier1/Tier2), zelfde wachtwoord en klanttoegang als s.bakker
--   200.000 alerts (ExternalId 'PERF-...'), verspreid over alle klanten en de laatste 90 dagen
-- Herhaalbaar: eerdere perf-data wordt eerst verwijderd.

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;   -- nodig voor de gefilterde indexen; sqlcmd zet dit standaard uit

DECLARE @template uniqueidentifier = (SELECT Id FROM Users WHERE Email = 's.bakker@soc.example');
IF @template IS NULL
    THROW 50000, 'Gebruiker s.bakker@soc.example ontbreekt: start de API eerst één keer in Development met DevSeed:Password.', 1;

DECLARE @tier1 uniqueidentifier = (SELECT Id FROM Roles WHERE [Key] = 'Tier1');
DECLARE @tier2 uniqueidentifier = (SELECT Id FROM Roles WHERE [Key] = 'Tier2');

BEGIN TRANSACTION;

-- Opruimen van een vorige run
DELETE FROM Alerts WHERE ExternalId LIKE 'PERF-%';
DELETE t FROM TenantAccesses t JOIN Users u ON u.Id = t.UserId WHERE u.Email LIKE 'perf[0-9][0-9]@soc.example';
DELETE FROM UserSessions WHERE UserId IN (SELECT Id FROM Users WHERE Email LIKE 'perf[0-9][0-9]@soc.example');
DELETE FROM Users WHERE Email LIKE 'perf[0-9][0-9]@soc.example';

-- 50 testgebruikers
;WITH n AS (SELECT TOP (50) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i FROM sys.all_objects)
INSERT INTO Users (Id, Name, Email, PasswordHash, MfaEnabled, FailedLoginAttempts, LockedUntil, LastSignIn,
                   Status, CustomerAccess, MfaConfirmed, MfaSecret, CustomerId, RoleId, MfaLastTimeStep, SecurityStamp)
SELECT NEWID(), CONCAT('Perf gebruiker ', RIGHT(CONCAT('0', i), 2)),
       CONCAT('perf', RIGHT(CONCAT('0', i), 2), '@soc.example'),
       t.PasswordHash, 0, 0, NULL, NULL, 'Active', t.CustomerAccess, 0, NULL, NULL,
       CASE WHEN i % 2 = 1 THEN @tier1 ELSE @tier2 END, NULL, CONVERT(nvarchar(36), NEWID())
FROM n CROSS JOIN Users t
WHERE t.Id = @template;

-- Zelfde klanttoegang als de template-gebruiker
INSERT INTO TenantAccesses (UserId, CustomerId, GrantedAt, AccessLevel, ExpiresAt, GrantedById)
SELECT u.Id, ta.CustomerId, SYSUTCDATETIME(), ta.AccessLevel, NULL, ta.GrantedById
FROM Users u CROSS JOIN TenantAccesses ta
WHERE u.Email LIKE 'perf[0-9][0-9]@soc.example' AND ta.UserId = @template;

-- Rechten van een analist. Een verse database geeft Tier1/Tier2 bijna niets; in productie stelt
-- een beheerder dit in op de rollenpagina.
INSERT INTO RolePermissions (PermissionsKey, RoleId)
SELECT p.[Key], r.Id
FROM Permissions p CROSS JOIN Roles r
WHERE r.Id IN (@tier1, @tier2)
  AND p.[Key] IN ('alert.read', 'alert.triage', 'ticket.read', 'ticket.update', 'ticket.assign', 'customer.read')
  AND NOT EXISTS (SELECT 1 FROM RolePermissions rp WHERE rp.RoleId = r.Id AND rp.PermissionsKey = p.[Key]);

COMMIT;

-- 200.000 alerts, in blokken van 50.000 zodat het transactielog klein blijft
DECLARE @customers TABLE (rn int IDENTITY(0, 1), Id int);
INSERT INTO @customers (Id) SELECT Id FROM Customers ORDER BY Id;
DECLARE @nCustomers int = (SELECT COUNT(*) FROM @customers);

DECLARE @titles TABLE (rn int IDENTITY(0, 1), Title nvarchar(200), Detail nvarchar(200));
INSERT INTO @titles (Title, Detail) VALUES
 (N'Brute force login attempts on VPN gateway', N'FortiGate VPN'),
 (N'Suspicious PowerShell execution', N'Defender for Endpoint'),
 (N'Ransomware behaviour: mass file encryption', N'CrowdStrike Falcon'),
 (N'Outbound traffic to known C2 server', N'Palo Alto NGFW'),
 (N'Impossible travel sign-in', N'Entra ID'),
 (N'Malware detected in email attachment', N'Microsoft Defender for Office'),
 (N'Port scan from internal host', N'Darktrace'),
 (N'Privilege escalation via scheduled task', N'Sysmon'),
 (N'DNS tunneling suspected', N'Zeek'),
 (N'Credential dumping (LSASS access)', N'Defender for Endpoint'),
 (N'Unusual data upload to cloud storage', N'Netskope'),
 (N'Disabled antivirus on endpoint', N'Sophos Central');
DECLARE @nTitles int = (SELECT COUNT(*) FROM @titles);

DECLARE @batch int = 0;
WHILE @batch < 4
BEGIN
    ;WITH n AS (
        SELECT TOP (50000) @batch * 50000 + ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i
        FROM sys.all_objects a CROSS JOIN sys.all_objects b)
    INSERT INTO Alerts (Source, Severity, Timestamp, Status, CustomerId, TicketId, Title, AssignedUserId, Score,
                        SourceDetail, ClosedAt, Description, ExternalId)
    SELECT CHOOSE(i % 3 + 1, 'SIEM', 'EDR', 'NDR'),
           i % 4,                                                    -- Severity 0..3
           DATEADD(SECOND, -((i * 7919) % (90 * 24 * 3600)), SYSUTCDATETIME()),
           CASE WHEN i % 50 = 0 THEN 'New' WHEN i % 50 = 1 THEN 'In triage'
                WHEN i % 3 = 0 THEN 'Linked' ELSE 'FalsePositive' END,
           c.Id, NULL,
           CONCAT(t.Title, ' #', i),
           NULL, (i * 37) % 101, t.Detail,
           CASE WHEN i % 50 IN (0, 1) THEN NULL ELSE DATEADD(SECOND, -((i * 7919) % (90 * 24 * 3600)) + 3600, SYSUTCDATETIME()) END,
           CONCAT(N'Gegenereerde testalert ', i, N' voor de performancetest.'),
           CONCAT('PERF-', i)
    FROM n
    JOIN @customers c ON c.rn = i % @nCustomers
    JOIN @titles t ON t.rn = i % @nTitles;
    SET @batch += 1;
END;

SELECT (SELECT COUNT(*) FROM Alerts) AS alerts,
       (SELECT COUNT(*) FROM Users WHERE Email LIKE 'perf[0-9][0-9]@soc.example') AS perf_users;
