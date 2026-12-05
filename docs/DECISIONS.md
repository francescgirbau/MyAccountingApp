# Decisions de producte

Decisions vigents del product owner. Són d'obligat compliment, com la Constitució d'ARCHITECTURE.md.
Només el PO hi afegeix o en canvia entrades (via ticket). La més nova primer.

| Data | Decisió | Motiu |
|---|---|---|
| 2026-12-05 | L'app existeix per mostrar el patrimoni de Francesc. Ordre: 1) fiabilitat (A5 + escriptures concurrents), 2) comptes, saldos i patrimoni actual, 3) evolució mensual des del 2021, 4) còpia de seguretat fora de l'ordinador, 5) importar l'històric 2015–2020. Per al patrimoni, el punt de partida són els saldos de cada compte a 2021-01-01. L'històric d'abans del 2021 (despeses, 2015–2020) es conserva i s'importarà més endavant; mai s'esborra cap transacció. | L'objectiu principal no està cobert: l'app no té comptes ni saldos. Abans del 2021 no hi havia inversions, però l'històric s'ha de preservar. |
| 2026-12-05 | Una sessió de Code = un ticket = una branca = un PR. Bugs fora d'abast van a `docs/BACKLOG.md`. | Evitar cadenes de canvis no revisats. |
| 2026-12-05 | Claude Code s'executa a Windows (pestanya Code de l'app, shell Git Bash). Sense WSL. | Un sol entorn. |
| 2026-12-05 | El vault no es desactiva ni es "pausa" durant el desenvolupament. | Les còpies en clar van crear dues fonts de dades divergents. |
| 2026-12-05 | Ruta de dades única: `Storage:DataDirectory` → `<repo>/data` en dev, `/app/data` a Docker (#232). | Abans la carpeta depenia del directori d'arrencada. |
| 2026-12-05 | Development treballa sempre amb dades reals, amb el vault actiu. Una sola font de veritat: `data/*.enc`. | Dades reals sense duplicar-les en clar. |
