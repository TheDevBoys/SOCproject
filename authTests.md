# Authenticatietests: gevonden fouten

**Datum:** 16 december 2026
**Getest op:** `staging` (commit `ff2f2b1`)


## 1. MFA-lockout te omzeilen `Opgelost`

- **Waar:** `AuthService.cs`, `LoginAsync`
- **Wat ging er mis:** een juist wachtwoord zette de teller voor foute pogingen op nul, nog vóór de MFA-controle.
- **Gevolg:** wie het wachtwoord kende, kon vier MFA-codes raden, opnieuw inloggen en doorgaan zonder dat het account vergrendelde.
- **Oplossing:** de teller gaat pas op nul als de hele login klaar is. Bij accounts met MFA is dat na een juiste code.
- **Test:** `RepeatingPasswordStep_DoesNotResetFailedMfaAttempts`

## 2. Gelijktijdige foute logins tellen niet allemaal mee `Opgelost`

- **Waar:** `AuthService.cs`, `RegisterFailedAttemptAsync`
- **Wat ging er mis:** de teller werd eerst gelezen en daarna teruggeschreven. Vijf foute logins tegelijk telden in de test als één.
- **Gevolg:** met parallelle pogingen was de lockout te ontwijken.
- **Oplossing:** de database hoogt de teller zelf op, zodat elke poging meetelt.
- **Test:** `ConcurrentFailedPasswords_AreAllCounted`

## 3. Bestaande accounts zijn te herkennen `Opgelost`

- **Waar:** `AuthService.cs`, `LoginAsync`
- **Wat ging er mis:** bij een onbekend, inactief of vergrendeld account werd het wachtwoord niet gecontroleerd.
- **Gevolg:** het antwoord kan daardoor sneller komen, wat verraadt welke e-mailadressen een actief account hebben. Het tijdsverschil zelf is niet gemeten.
- **Oplossing:** elke loginpoging voert nu precies één wachtwoordcontrole uit.
- **Test:** `Login_PerformsEqualPasswordWorkForEveryAccountState`

## 4. Poging tot eigen MFA-reset ontbreekt in de audit log `Opgelost`

- **Waar:** `UsersController.cs`, `ResetMfa`
- **Wat ging er mis:** de controller weigerde de poging voordat de auditregel werd geschreven.
- **Gevolg:** de reset werd wel geblokkeerd, maar de poging was niet terug te zien.
- **Oplossing:** de service handelt de weigering af en schrijft een auditregel.
- **Test:** `SelfServiceReset_IsDeniedAndAudited`

## 5. Nieuw wachtwoord mag gelijk zijn aan het oude `Opgelost`

- **Waar:** `AuthService.cs`, `ChangePasswordAsync` en `PasswordResetService.cs`, `CompleteAsync`
- **Wat ging er mis:** het nieuwe wachtwoord werd niet met het huidige vergeleken.
- **Gevolg:** een uitgelekt wachtwoord bleef werken, terwijl de app meldde dat het gewijzigd was.
- **Oplossing:** hetzelfde wachtwoord wordt geweigerd, bij wijzigen en bij "wachtwoord vergeten". De resetlink blijft daarna bruikbaar.
- **Tests:** `CurrentPassword_CannotBeReusedAsNewPassword` en `CurrentPassword_CannotBeReusedAndKeepsTokenValid`

## 6. Teller blijft staan na een verlopen lockout `Opgelost`

- **Waar:** `AuthService.cs`, `RegisterFailedAttemptAsync`
- **Wat ging er mis:** na een verlopen lockout bleef de teller op vijf staan.
- **Gevolg:** één nieuwe fout, zoals een typfout in de MFA-code, vergrendelde het account direct weer voor 15 minuten.
- **Oplossing:** is de lockout verlopen, dan telt de eerste nieuwe fout weer als poging één.
- **Test:** `FailedMfaCodeAfterExpiredLock_StartsNewCount`

## Overige aandachtspunten

- Een actieve sessie wordt steeds verlengd en heeft geen maximale duur.
- Het accepteren van uitnodigingen heeft geen rate limiting.

## Tests draaien

Docker moet aanstaan voor de integratietests.


`dotnet test backend/SocManagement.Api.UnitTests`
`dotnet test backend/SocManagement.Api.IntegrationTests`

