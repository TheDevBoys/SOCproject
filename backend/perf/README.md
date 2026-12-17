# Performancetest

Test voor issue #92. De eisen uit D2:

- Gewone acties (een lijst openen, een ticket wijzigen) zijn binnen **2 seconden** klaar.
- Zoeken is binnen **3 seconden** klaar.

Dat moet gelden bij **200.000 alerts** in de database en **50 gebruikers tegelijk**. De test kijkt naar het 95e percentiel (p95): 95% van de requests moet binnen de tijd blijven.

De test draait **lokaal**, op een eigen testdatabase. Nooit op Azure: de data is nep en de belasting kost daar geld.

## Bestanden

| Bestand | Wat het doet |
|---|---|
| `seed-perf.sql` | Zet 200.000 alerts en 50 testgebruikers (`perf01` t/m `perf50@soc.example`) in de testdatabase. Kan vaker draaien. |
| `loadtest.py` | De belastingtest. Alleen Python-standaardbibliotheek, je hoeft niets te installeren. |
| `resultaat-*.md` | Uitkomsten van eerdere runs. |

## Wat de test doet

Elke testgebruiker werkt als een analist en doet steeds een van deze acties, met 1 tot 3 seconden denktijd ertussen:

| Kans | Actie | Soort |
|---|---|---|
| 30% | Alertqueue openen (soms een latere pagina of een filter), dan een alert openen, soms jezelf toewijzen | gewoon |
| 30% | Caselijst openen, dan een case en de historie openen | gewoon |
| 20% | Globaal zoeken (`/api/search`) | zoeken |
| 20% | Zoeken in de alertqueue (`/api/alerts?search=`) | zoeken |

## Zelf draaien

Nodig: SQL Server (Express is genoeg), .NET 10 en Python 3.

1. **Lege testdatabase met alle migraties**, vanuit `backend/SocManagement.Api`:
   ```
   dotnet ef database update --connection "Server=.\SQLEXPRESS;Database=socdb_perf;Trusted_Connection=True;TrustServerCertificate=True"
   ```
2. **Basisdata**: start de API één keer in Development tegen die database. De DevDataSeeder maakt dan rollen, klanten en gebruikers aan. Kies zelf een wegwerp-wachtwoord:
   ```powershell
   $env:ASPNETCORE_ENVIRONMENT="Development"; $env:ASPNETCORE_URLS="http://localhost:5099"
   $env:ConnectionStrings__SocDb="Server=.\SQLEXPRESS;Database=socdb_perf;Trusted_Connection=True;TrustServerCertificate=True"
   $env:DevSeed__Password="<wegwerp-wachtwoord>"
   dotnet run -c Release
   ```
   Stop de API zodra `/health` antwoordt.
3. **Testdata**:
   ```
   sqlcmd -S ".\SQLEXPRESS" -E -C -I -d socdb_perf -i backend/perf/seed-perf.sql
   ```
4. **API starten in Production-stand**, net als op Azure. Gebruik dezelfde regels als bij stap 2, maar met `$env:ASPNETCORE_ENVIRONMENT="Production"`.
5. **Test draaien**:
   ```
   python backend/perf/loadtest.py --password "<wegwerp-wachtwoord>" --users 50 --minutes 5 --out backend/perf/resultaat-JJJJ-MM-DD.md
   ```
   Eerst loggen de 50 gebruikers in. Dat duurt ongeveer 5 minuten, want de API staat maar 10 logins per minuut per IP-adres toe. Daarna volgt 5 minuten belasting.

## Waar je op moet letten

- De test meet de API en de database, niet de browser en niet Netlify. Op Azure komt daar netwerktijd bij.
- De testdatabase geeft Tier1 en Tier2 de rechten van een analist (`alert.read`, `alert.triage`, `ticket.read`, `ticket.update`, `ticket.assign`, `customer.read`). Een verse database geeft die rollen bijna niets.
- Een lokale pc is sneller dan het gratis Azure-plan. Een goede uitslag lokaal betekent dus niet automatisch een goede uitslag op Azure.
