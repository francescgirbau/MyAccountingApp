# Decisions de producte

Decisions vigents del product owner. Són d'obligat compliment, com la Constitució d'ARCHITECTURE.md.
Només el PO hi afegeix o en canvia entrades (via ticket). La més nova primer.

| Data | Decisió | Motiu |
|---|---|---|
| 2026-12-05 | Una sessió de Code = un ticket = una branca = un PR. Bugs fora d'abast van a `docs/BACKLOG.md`. | Evitar cadenes de canvis no revisats. |
| 2026-12-05 | Claude Code s'executa a Windows (pestanya Code de l'app, shell Git Bash). Sense WSL. | Un sol entorn. |
| 2026-12-05 | El vault no es desactiva ni es "pausa" durant el desenvolupament. | Les còpies en clar van crear dues fonts de dades divergents. |
| 2026-12-05 | Ruta de dades única: `Storage:DataDirectory` → `<repo>/data` en dev, `/app/data` a Docker (#232). | Abans la carpeta depenia del directori d'arrencada. |
| 2026-12-05 | Development treballa sempre amb dades reals, amb el vault actiu. Una sola font de veritat: `data/*.enc`. | Dades reals sense duplicar-les en clar. |
