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
- We gebruiken geen story points, dus de grafiek telt issues.

## Nieuwe sprint starten

1. Maak een milestone `Sprint 6` met de regels `Start:` en `Einde:` in de beschrijving.
2. Zet de issues voor die sprint in de milestone.
3. De volgende run (of **Actions → Burndown → Run workflow**) tekent de nieuwe sprint.

## Trello-geschiedenis

Tot en met 15 december 2026 hield het team de sprint bij op Trello. De dagen van sprint 5 tot en met die datum komen uit `seed/sprint-5.csv`, gemaakt uit de kaartgeschiedenis van het Trello-bord. Toen telden kaarten in plaats van issues. Werk dat al klaar was vóór de overstap telt mee in de scope.
