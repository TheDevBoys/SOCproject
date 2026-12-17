# Burndown

De workflow **Burndown** (`.github/workflows/burndown.yml`) maakt elke avond om 23:00 een burndown-grafiek van de lopende sprint. Hij doet dat ook meteen als er een issue wordt geopend, gesloten of aan een sprint wordt toegevoegd. De grafiek staat in de issue **📉 Burndown van de lopende sprint**. De afbeeldingen en de cijfers (CSV) staan in de branch `burndown`.

## Hoe werkt het?

- **Een sprint is een milestone** met de naam `Sprint N`. In de beschrijving van de milestone staan twee regels:
  ```
  Start: 2026-12-03
  Einde: 2026-12-17
  ```
- **Open**: het aantal issues in de milestone dat nog niet gesloten is.
- **Scope**: alle issues in de milestone, open en gesloten. Stijgt de scope, dan is er werk bijgekomen.
- **Ideaal**: een rechte lijn van het aantal open issues op de eerste dag naar 0 op de laatste dag.
- Een issue is **klaar** zodra hij gesloten is. Schrijf in je pull request `Closes #nummer`, dan gaat hij vanzelf dicht na de merge.
- **Story points**: vanaf sprint 6 telt de grafiek punten in plaats van issues. Zie hieronder.

## Story points

- De punten komen uit het veld **Size** op het [projectbord](https://github.com/orgs/TheDevBoys/projects/2). Vul bij elk issue in de sprint een Size in. De maten tellen zo:

  | Size | XS | S | M | L | XL |
  |---|---|---|---|---|---|
  | Punten | 1 | 2 | 3 | 5 | 8 |

  Een getal in plaats van een maat mag ook; dat telt dan als zoveel punten.
- Heeft minstens één issue in de sprint een Size, dan telt de grafiek punten. Een issue zonder Size telt dan als **0**, dus vergeet er geen.
- Heeft geen enkel issue een Size, dan telt de grafiek gewoon issues, zoals eerst.
- Sprint 5 blijft issues tellen, omdat de dagen uit Trello kaarten tellen.
- De grafiek gebruikt de Size van nu, ook voor eerdere dagen. Pas je een Size aan, dan verschuift de hele lijn mee.
- Een Size aanpassen start de workflow niet. De grafiek ververst 's avonds, bij een wijziging aan een issue, of met **Run workflow**.

### Eenmalig instellen

De standaard-token van GitHub Actions mag het projectbord niet lezen. Daarom is er een secret nodig:

1. Maak een **classic personal access token** met alleen de scope `read:project` (GitHub → Settings → Developer settings → Personal access tokens). Geef hem een vervaldatum na het einde van het project.
2. Zet hem in de repository als secret **`PROJECT_TOKEN`** (Settings → Secrets and variables → Actions → New repository secret).

Zonder dat secret blijft de grafiek issues tellen; er gaat dan niets stuk.

## Nieuwe sprint starten

1. Maak een milestone `Sprint 6` met de regels `Start:` en `Einde:` in de beschrijving.
2. Zet de issues voor die sprint in de milestone.
3. De volgende run (of **Actions → Burndown → Run workflow**) tekent de nieuwe sprint.

## Trello-geschiedenis

Tot en met 15 december 2026 hield het team de sprint bij op Trello. De dagen van sprint 5 tot en met die datum komen uit `seed/sprint-5.csv`, gemaakt uit de kaartgeschiedenis van het Trello-bord. Toen telden kaarten in plaats van issues. Werk dat al klaar was vóór de overstap telt mee in de scope.
