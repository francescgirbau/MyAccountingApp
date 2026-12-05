# MyAccountingApp — Backlog

Bugs i millores detectats fora d'abast; el PO decideix quan es fan.

## Robustesa de la cua de pendents

- **Què**: tres problemes de `pending_conversions.json` i del seu processament. Aparcat pel PO: es farà com un sol ticket després d'A5.
  - `fix/cua-pendents-processing-orfes` (PR #238, tancat): si el vault es bloqueja o l'API s'atura a mitja passada, els items queden en `Processing` per sempre i la data no es pot tornar a encuar. La branca els torna a processar i fa les passades del dispatcher d'una en una.
  - `fix/cua-pendents-escriptures-atomiques` (PR #239, tancat): el fitxer es reescriu sense exclusió; un encuat simultani a una marca d'estat pot perdre un item, revertir un estat, duplicar-lo o xocar amb el `.tmp`. La branca serialitza l'accés i fa atòmics l'encuat i les marques.
  - `fix/cua-pendents-failed-esgotats` (sense PR): una data amb els intents esgotats (`Failed`) no es torna a demanar mai, encara que es torni a sol·licitar i el proveïdor ja respongui. La branca només té el test que ho reprodueix, sense arreglament.
- **On**: `PendingWorkQueue`, `PendingWorkDispatcher` (Application) i `JsonPendingWorkRepository` (Core).
- **Com reproduir-lo**: els tests de cada branca, amb fakes i directoris temporals.
- **Gravetat**: mitjana (conversions FX que no s'arriben a obtenir).

## Escriptures concurrents als repositoris JSON

- **Què**: segons el commit que ho tracta, peticions simultànies poden perdre escriptures o fallar llegint a transaccions, portfolio, opcions, préstecs, moviments de préstec, preus de mercat i quota d'API. No verificat.
- **On**: repositoris `Composite*` i `Json*` (Core) i `ApiQuotaManager` (Application).
- **Com reproduir-lo**: tests de concurrència de la branca aparcada `fix/concurrencia-repositoris-json` (commit `580a172`, al remot, sense PR).
- **Gravetat**: alta si es confirma (pèrdua d'escriptures de dades financeres).

## El CI no publica la imatge Docker

- **Què**: el job `docker` només s'executa amb un push a `main`; la branca per defecte és `master`.
- **On**: `.github/workflows/ci.yml`.
- **Com reproduir-lo**: fusionar qualsevol PR a `master`; el job surt com a `skipped`.
- **Gravetat**: baixa.

## La ConsoleApp desa dades en clar dins del repo

- **Què**: fa servir `conversions.json` i `pending_conversions.json` amb ruta relativa i sense vault; hi ha un `conversions.json` a l'arrel i un altre al projecte (ignorats per git).
- **On**: `src/MyAccountingApp.ConsoleApp/Program.cs`.
- **Com reproduir-lo**: executar la ConsoleApp i mirar els fitxers creats al directori de treball.
- **Gravetat**: baixa (només caché de tipus de canvi i cua), però contradiu les regles de dades de `CLAUDE.md`.

## El context de build de Docker inclou dades i fitxers locals

- **Què**: `.dockerignore` no exclou `data/`, `csv/`, `import/`, `logs/` ni `.claude/`; `COPY . .` els copia a l'etapa de build (a la imatge final només hi va la publicació).
- **On**: `.dockerignore` i `src/MyAccountingApp.Api/Dockerfile`.
- **Com reproduir-lo**: `docker compose build` i inspeccionar `/src` a l'etapa `build`.
- **Gravetat**: mitjana (extractes en clar queden a la memòria cau local de Docker).

## El ROADMAP té l'identificador `S3` repetit

- **Què**: dues files diferents porten `S3` (la política CORS i el `gate.sh` a Git Bash).
- **On**: `docs/ROADMAP.md`.
- **Com reproduir-lo**: cercar `| S3 |` al fitxer.
- **Gravetat**: baixa (només documentació).

## El CLAUDE.md encara parla de Claude Code al terminal

- **Què**: la secció "Rols" diu "Claude Code, terminal", però `docs/DECISIONS.md` fixa que s'executa a la pestanya Code de l'app.
- **On**: `CLAUDE.md`, secció "Rols".
- **Com reproduir-lo**: comparar la secció amb la taula de decisions.
- **Gravetat**: baixa (només documentació).
