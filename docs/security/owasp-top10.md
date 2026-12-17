# Beveiligingscheck OWASP Top 10

Issue #93 · gecontroleerd op 17 december 2026 · branch `staging` (commit `f9ed67d`) · lijst: [OWASP Top 10:2025](https://owasp.org/Top10/2025/)

Per punt staat hieronder wat er is gecontroleerd, wat de uitkomst is en wat er met een bevinding is gedaan: **opgelost** in deze PR, of **risico** met een reden.

## Samenvatting

| # | Punt | Uitkomst |
|---|---|---|
| A01 | Broken Access Control | ✅ In orde |
| A02 | Security Misconfiguration | 🔧 2 bevindingen opgelost, 1 risico |
| A03 | Software Supply Chain Failures | 🔧 1 bevinding opgelost, 1 risico |
| A04 | Cryptographic Failures | ⚠️ 1 risico |
| A05 | Injection | ✅ In orde |
| A06 | Insecure Design | ✅ In orde |
| A07 | Authentication Failures | ✅ In orde |
| A08 | Software or Data Integrity Failures | ⚠️ 1 risico |
| A09 | Security Logging and Alerting Failures | ⚠️ 1 risico |
| A10 | Mishandling of Exceptional Conditions | ⚠️ 1 risico |
| — | Geen secrets in Git | ✅ Niets gevonden |

## Geen secrets in Git

**Gecontroleerd:** alle toegevoegde regels in de hele geschiedenis (395 commits, alle branches) doorzocht op wachtwoorden, sleutels, tokens, connection strings, private keys en publish profiles. Ook gezocht naar bestanden als `.env`, `appsettings.Production.json`, `.pfx`, `.pem` en `*.PublishSettings`.

**Uitkomst:** geen secrets gevonden.
- `frontend/.env` bevat alleen `API_URL`, het openbare adres van de API.
- De wachtwoorden en MFA-sleutels in `IntegrationTests/TestData/test-accounts.json` en de unittests zijn verzonnen (`Fictional…`) en worden alleen in de testdatabase gebruikt.
- Echte secrets staan in user-secrets (lokaal) en in de App Service-instellingen en GitHub-secrets (Azure).

## A01 Broken Access Control

**Gecontroleerd:** alle 18 controllers.
- Er is een fallback policy: een endpoint zonder eigen `[Authorize]` vereist toch een ingelogde gebruiker.
- `[AllowAnonymous]` staat alleen op inloggen, uitloggen, wachtwoord vergeten/resetten, uitnodiging valideren/accepteren en `/health`.
- Elk endpoint met een ticket-, alert- of klantnummer controleert de klanttoegang (`CanAccessAsync` / `CanModifyAsync`). Geen toegang geeft 404, zodat je ook niet kunt zien dát iets bestaat.
- Rollen en klanttoegang beheren vraagt `role.manage`. Superuser-accounts zijn beschermd tegen wijzigen door anderen.
- Integratietests (`AuthorizationTests`) dekken 401/403.

**Uitkomst:** in orde.

## A02 Security Misconfiguration

**Gecontroleerd:** middleware in `Program.cs`, CORS, cookies, headers, Swagger, `netlify.toml` en `next.config.js`.

- Swagger en de mock-data staan alleen aan in Development. ✅
- Cookies zijn `HttpOnly`, `Secure` en `SameSite=Lax`. Een sessie verloopt na 8 uur, de MFA-stap na 5 minuten. ✅
- De API zet `nosniff`, `X-Frame-Options: DENY` en `Referrer-Policy: no-referrer`, en weigert cross-site wijzigingen. ✅
- De API is alleen bereikbaar via Netlify (ondertekend verzoek, `x-nf-sign`). Een direct verzoek naar Azure krijgt 403. ✅

| Bevinding | Wat we deden |
|---|---|
| CORS stond `http://localhost:3000` **met cookies** toe, ook in productie. | 🔧 **Opgelost:** alleen nog in Development. |
| De frontend stuurde geen beveiligingsheaders, dus de site kon in een iframe van een andere site geladen worden (clickjacking). | 🔧 **Opgelost:** `X-Frame-Options`, `frame-ancestors 'none'`, `nosniff`, `Referrer-Policy`, `Permissions-Policy` en HSTS in `next.config.js`. |
| Er is geen volledige Content-Security-Policy (CSP) voor scripts. | ⚠️ **Risico:** Next.js zet inline scripts in de pagina. Een strenge CSP vraagt eerst nonces via middleware. De kans op XSS is klein, want React escapet alle tekst en de code gebruikt nergens `dangerouslySetInnerHTML`, `innerHTML` of `eval`. Aanbevolen voor een volgende sprint. |

## A03 Software Supply Chain Failures

**Gecontroleerd:** `dotnet list package --vulnerable --include-transitive` voor alle drie de .NET-projecten, `npm audit` voor de frontend, en de GitHub Actions-workflows.

- NuGet: geen kwetsbare pakketten. ✅
- Workflows: minimale rechten (`contents: read`), geen `pull_request_target`, de deploy gebruikt een secret. ✅

| Bevinding | Wat we deden |
|---|---|
| `vite` 8.3.6 (kritiek, [GHSA-p4f5-76q4-ffq7](https://github.com/advisories/GHSA-p4f5-76q4-ffq7)) en `semver` 7.8.5 (middel, [GHSA-rfgr-cjwv-66j6](https://github.com/advisories/GHSA-rfgr-cjwv-66j6)). vite zit in vitest en de Tailwind-plugin en raakt alleen de laptops van ontwikkelaars, niet productie. | 🔧 **Opgelost:** bijgewerkt naar vite 8.4.4 en semver 7.8.6. `npm audit` meldt 0. De tests (34) en de build slagen. |
| Actions staan op een versielabel (`actions/checkout@v4`, `azure/webapps-deploy@v3`), niet op een vaste commit-SHA. | ⚠️ **Risico:** als zo'n label wordt gekaapt, draait er andere code met toegang tot de deploy-secret. Het zijn officiële actions van GitHub en Microsoft, dus de kans is klein. Aanbevolen: Dependabot aanzetten voor `github-actions`, `nuget` en `npm`. |

## A04 Cryptographic Failures

**Gecontroleerd:** opslag van wachtwoorden, reset- en uitnodigingstokens, MFA-geheimen en de databaseverbinding.

- Wachtwoorden: ASP.NET `PasswordHasher` (PBKDF2 met salt). ✅
- Reset- en uitnodigingstokens: 32 willekeurige bytes uit `RandomNumberGenerator`, in de database alleen als SHA-256-hash. ✅
- MFA-geheimen: versleuteld met ASP.NET Data Protection. ✅
- Azure SQL dwingt TLS af. ✅

| Bevinding | Wat we deden |
|---|---|
| De Data Protection-sleutels staan **onversleuteld** in dezelfde database (`DataProtectionKeys`). Wie de hele database krijgt, kan de MFA-geheimen ontsleutelen. | ⚠️ **Risico:** dit oplossen vraagt een sleutelkluis (Azure Key Vault, `ProtectKeysWithAzureKeyVault`). Dat valt buiten het gratis plan en deze sprint. De database is alleen bereikbaar vanaf de API en IP-adressen op de allowlist. Aanbevolen bij de overstap naar de productieserver (TransIP). |

## A05 Injection

**Gecontroleerd:** alle databasequery's, CSV-exports en de frontend.

- Alle query's lopen via EF Core en zijn dus geparametriseerd. De twee keer `SqlQueryRaw` (applocks in `PasswordResetService` en `RetentionService`) gebruiken `{0}`-parameters. ✅
- De CSV-export van het auditlog zet een `'` voor cellen die met `=`, `+`, `-`, `@`, tab of `|` beginnen, tegen formule-injectie in Excel. ✅
- De frontend gebruikt geen `dangerouslySetInnerHTML`, `innerHTML`, `eval` of `new Function`. ✅

**Uitkomst:** in orde.

## A06 Insecure Design

**Gecontroleerd:** rate limits, klantscheiding en de regels rond toegang.

- Rate limits: inloggen 10 per minuut per IP, wachtwoord-reset 5 per kwartier, gevoelige acties 5 per 5 minuten, ingestie 60 per minuut. ✅
- Klanten zien nooit gegevens of namen van andere klanten. Toegangsaanvragen zijn in de tijd beperkt (1 uur tot 30 dagen) en worden door een beheerder goedgekeurd. ✅
- Retentie heeft een legal hold, zodat bewijs voor een lopende zaak niet wordt opgeruimd. ✅

**Uitkomst:** in orde.

## A07 Authentication Failures

**Gecontroleerd:** inloggen, blokkering, wachtwoordregels, MFA, sessies en wachtwoord-reset.

- Na 5 mislukte pogingen gaat het account 15 minuten op slot. ✅
- Een wachtwoord heeft 12 tot 256 tekens, en een nieuw wachtwoord mag niet gelijk zijn aan het huidige. ✅
- MFA (TOTP) met bescherming tegen hergebruik van een code (`MfaLastTimeStep`). ✅
- Sessies worden in de database bijgehouden en kunnen worden ingetrokken. Na een wachtwoordwissel verandert de `SecurityStamp`. ✅
- "Wachtwoord vergeten" geeft altijd hetzelfde antwoord, zodat je niet kunt uitzoeken welke e-mailadressen bestaan. De resetlink is 15 minuten geldig en werkt één keer. ✅

**Uitkomst:** in orde.

## A08 Software or Data Integrity Failures

**Gecontroleerd:** bewijsbestanden (upload en download), de proxy-ondertekening en de deploy.

- Uploads: maximaal 10 MB. De bestandsnaam wordt opgeschoond (`../` wordt verwijderd), het bestand wordt in de database bewaard en niet op schijf. ✅
- Downloads: altijd `application/octet-stream` met `nosniff`, dus de browser opent het bestand nooit zelf. Elke download komt in het auditlog. ✅
- Verzoeken van Netlify zijn ondertekend met HMAC-SHA256, met een vervaltijd en vergelijking in constante tijd. ✅

| Bevinding | Wat we deden |
|---|---|
| Bewijsbestanden worden niet op malware gescand. | ⚠️ **Risico:** in een SOC is bewijs vaak juist malware. Analisten openen bestanden in een geïsoleerde omgeving. De download dwingt opslaan af en zet de download in het auditlog. Een scan zou ook bewijs blokkeren dat nodig is. |

## A09 Security Logging and Alerting Failures

**Gecontroleerd:** het auditlog.

- Gelogd worden onder meer: geslaagde en mislukte logins, blokkeringen, MFA-gebeurtenissen, gebruikers- en rolwijzigingen, toegang tot klanten en downloads van bewijs. IP-adressen zijn alleen zichtbaar voor de superuser. Er is een bewaartermijn via retentie. ✅

| Bevinding | Wat we deden |
|---|---|
| Er is geen automatische melding bij verdachte patronen, bijvoorbeeld veel blokkeringen in korte tijd. | ⚠️ **Risico:** de gegevens staan in het auditlog en zijn te filteren en te exporteren, maar iemand moet er actief naar kijken. Aanbevolen: Azure Monitor-alert op het aantal `Account locked`-regels. |

## A10 Mishandling of Exceptional Conditions

**Gecontroleerd:** foutafhandeling en gedrag bij ontbrekende configuratie.

- In Production geeft een onverwachte fout een 500 zonder stacktrace of interne details. ✅
- Fouten bij de proxy-ondertekening (ongeldig base64 of JSON) geven 403, geen crash. ✅
- Een ontbrekende `Frontend:BaseUrl` stopt een uitnodiging met een duidelijke fout. ✅

| Bevinding | Wat we deden |
|---|---|
| `NetlifyProxyMiddleware` laat **alle** verzoeken door als `NetlifyProxy:SigningSecret` leeg is (fail-open). | ⚠️ **Risico:** op Azure is het secret ingesteld. Gecontroleerd op 17-12-2026: een direct verzoek naar de API krijgt 403 "Requests must go through the frontend.". Het gaat pas mis als iemand de instelling weghaalt. Aanbevolen: bij het opstarten in Production stoppen als het secret ontbreekt. |

## Opgelost in deze PR

1. `frontend/package-lock.json`: vite 8.4.4 en semver 7.8.6 (A03).
2. `backend/SocManagement.Api/Program.cs`: `localhost:3000` alleen in Development (A02). De integratietests zetten de origin nu zelf.
3. `frontend/next.config.js`: beveiligingsheaders op elke pagina (A02).

## Aanbevolen voor later

| Prioriteit | Wat | Punt |
|---|---|---|
| Hoog | Starten weigeren in Production als `NetlifyProxy:SigningSecret` ontbreekt | A10 |
| Middel | Dependabot aanzetten (`github-actions`, `nuget`, `npm`) | A03 |
| Middel | Volledige CSP met nonces | A02 |
| Middel | Azure Monitor-alert op blokkeringen | A09 |
| Laag | Data Protection-sleutels in Azure Key Vault | A04 |
| Laag | Actions vastzetten op een commit-SHA | A03 |
