# SOCproject
Semester 3 SOC project

Vereisten: Node.js met npm en de .NET 10 SDK.

Installeer vanuit de hoofdmap de dependencies:

```sh
npm ci
npm --prefix frontend ci
```

Start vanuit de hoofdmap:

- `npm run dev`: frontend en backend samen.
- `npm run frontend`: alleen de frontend.
- `npm run backend`: alleen de backend.

De frontend draait standaard op http://localhost:3000 en de backend op http://localhost:3001.
De backend heeft een statusendpoint op http://localhost:3001/health.
`npm run backend` gebruikt het Development-profiel. Swagger UI is dan beschikbaar op
http://localhost:3001/swagger en de OpenAPI-beschrijving op http://localhost:3001/swagger/v1/swagger.json.
Swagger is alleen ingeschakeld in Development.
De frontend laadt wijzigingen automatisch. Herstart de backend na wijzigingen aan de C#-code.
Met Ctrl+C stop je de gestarte servers.

Vanuit de map `frontend` kun je ook rechtstreeks `npm ci` en `npm run dev` uitvoeren.

## Tests

Draai de tests vanuit de hoofdmap:

```sh
dotnet test backend/SocManagement.Api.UnitTests
dotnet test backend/SocManagement.Api.IntegrationTests
npm --prefix frontend test
```

Voor de integratietests moet Docker draaien: ze starten zelf een tijdelijke SQL Server.
Bij elke pull request naar `staging` of `main` draaien de backendtests, Vitest en de frontendbuild automatisch in GitHub Actions. Playwright draait lokaal op aanvraag.

### Frontend testen met Playwright

Gebruik Node.js, de .NET 10 SDK en een draaiende Docker-installatie. Voer vanuit de hoofdmap na het installeren van de dependencies de volgende opdrachten uit.

```sh
npm --prefix frontend exec -- playwright install chromium
npm run test:e2e
npm run test:e2e:report
```

Met `npm run test:e2e:ui` kun je tests interactief uitvoeren. Met `npm run test:e2e -- customer-access --headed` volg je alleen de tests voor klanttoegang in Chromium.

Playwright bouwt de frontend en start Next.js (3410), de API (3411) en de lokale testserver (3412). De eerste start kan langer duren door het downloaden van SQL Server. De testserver gebruikt de bestaande integratietestaccounts, een tijdelijke SQL Server-container en een lokale vervanger voor de externe e-mailprovider. De aanmeldtests doorlopen het inlogscherm. Andere tests melden zich vooraf via de API aan met de sessie van de browser.

Gebruik één worker. De tests delen de tijdelijke database en zetten die voor elk scenario terug naar een bekende toestand. Bij het afsluiten wordt de container verwijderd. De gewone frontendtests blijven apart uitvoerbaar met `npm --prefix frontend test`.

Het laatste HTML-rapport staat in `frontend/playwright-report`. Bij fouten bevat het een screenshot en trace. Bewaar voor D4 de hele rapportmap voordat je opnieuw test. De rapportage en traces kunnen testgegevens en sessiecookies bevatten en zijn uitgesloten van Git.
