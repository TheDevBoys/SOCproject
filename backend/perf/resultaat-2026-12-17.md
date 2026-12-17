# Resultaat performancetest 2026-12-17 14:30

50 gebruikers tegelijk, 5 minuten, 9843 requests, 0 mislukt (0.00%).

Tijden in milliseconden.

| Soort | Aantal | Gemiddeld | Mediaan | p95 | Max |
|---|---|---|---|---|---|
| Gewone acties | 7874 | 96 | 23 | 380 | 8591 |
| Zoeken | 1969 | 688 | 670 | 1948 | 9302 |

| Actie | Aantal | Gemiddeld | Mediaan | p95 | Max |
|---|---|---|---|---|---|
| alertlijst | 1497 | 413 | 252 | 798 | 8591 |
| alert openen | 1497 | 23 | 22 | 47 | 95 |
| alert toewijzen | 434 | 30 | 16 | 84 | 131 |
| caselijst | 1482 | 24 | 22 | 53 | 176 |
| case openen | 1482 | 22 | 21 | 46 | 166 |
| case historie | 1482 | 12 | 4 | 34 | 59 |
| zoeken | 1009 | 113 | 27 | 844 | 2491 |
| alerts zoeken | 960 | 1292 | 1062 | 2282 | 9302 |

| Eis | p95 | Uitkomst |
|---|---|---|
| Gewone acties binnen 2 s | 380 ms | ✅ gehaald |
| Zoeken binnen 3 s | 1948 ms | ✅ gehaald |

## Omgeving

- Lokale pc: AMD Ryzen 7 5800H (8 kernen), 16 GB RAM, Windows 11
- SQL Server 2025 Express, database `socdb_perf` met 200.100 alerts (`seed-perf.sql`)
- API: Release-build, .NET 10, Production-stand, zelfde pc als de database
- Belasting: `loadtest.py --users 50 --minutes 5`

## Conclusie

- Beide eisen gehaald: gewone acties p95 380 ms (eis 2 s), zoeken p95 1,9 s (eis 3 s). Geen mislukte requests.
- **Zoeken in de alertqueue** is het traagst: p95 2,3 s, dicht bij de grens van 3 s. Dat komt doordat `Title.Contains(...)` en `SourceDetail.Contains(...)` een `LIKE '%...%'` worden, die door alle alerts moet lezen. Bij meer alerts dan 200.000 wordt dit als eerste te traag. Mogelijke verbetering: full-text index op `Alerts.Title`.
- **De alertlijst** heeft af en toe een uitschieter (max 8,6 s), vermoedelijk wanneer veel zoekopdrachten tegelijk de database bezighouden. Het gemiddelde (0,4 s) en p95 (0,8 s) zijn ruim binnen de eis.
- Dit is gemeten op een lokale pc. Het gratis Azure SQL-plan heeft minder rekenkracht, en via Netlify komt er netwerktijd bij. Op Azure zullen de tijden dus hoger liggen.
