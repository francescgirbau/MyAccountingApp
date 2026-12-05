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

## El `Source` dels lots del portfolio es perd en recarregar

- **Què**: `AssetTransaction.Source` s'escriu a `portfolio.json` però no es torna a llegir (setter privat i cap paràmetre al constructor). Després de reiniciar o desbloquejar, els lots surten sense procedència, i la següent escriptura del portfolio l'esborra del fitxer per a tots els lots. `ImportService` desa la procedència dels lots importats en aquest camp. La restauració d'una còpia de seguretat també deserialitza `AssetTransaction`, o sigui que previsiblement la perd igual (no comprovat).
- **On**: `src/MyAccountingApp.Domain/Entities/AssetTransaction.cs`.
- **Com reproduir-lo**: treure el `Skip` de `PortfolioGoldenTests.Current_KeepsLotSource`.
- **Gravetat**: mitjana-alta (pèrdua d'un fet persistit; imports i quantitats no canvien).

## Formes antigues que ja no es carreguen

- **Què**: tres formes que l'historial de git permetia escriure i que ara perden files. No verificat si n'hi ha cap a `data/`.
  - `options.json` pla de `ca37181` (amb `Premium`, sense `Transaction`): es carrega buit sense cap error.
  - `portfolio.json` amb un lot `"Type": "Dividend"` (de `cbf9081` a `39100c9`): no es carrega cap lot, tampoc els bons.
  - `transactions.json` amb `Id` tot a zeros (`a262929`): la deduplicació per `Id` deixa només l'última fila i reescriu el fitxer.
- **On**: `JsonOptionTransactionRepository`, `JsonPortfolioRepository` i `JsonTransactionRepository` (Core).
- **Com reproduir-lo**: treure el `Skip` de `OptionsGoldenTests.Legacy_FlatShape_Loads`, `PortfolioGoldenTests.Legacy_DividendType_DoesNotLoseOtherLots` i `TransactionsGoldenTests.Legacy_EmptyIds_KeepEveryRow`.
- **Gravetat**: baixa (formes de l'època de prototip) si `data/` no en conté; alta si en conté.

## Un fitxer JSON il·legible es pot sobreescriure en silenci

- **Què**: `options.json`, `loans.json` i `loan-movements.json` il·legibles es carreguen buits i la següent alta reescriu el fitxer només amb la fila nova. A transaccions, portfolio i preus de mercat la reparació d'un fitxer truncat només funciona si el tall no cau després d'un objecte niuat (`Money`, `Transaction`); si hi cau, també es carrega buit (a transaccions, comprovat que la següent alta ho esborra tot). En canvi `conversions.json`, `pending_conversions.json` i `api_quota.json` llancen una excepció.
- **On**: repositoris `Json*` (Core).
- **Com reproduir-lo**: tests `*_Truncated_*` i `*_CutAfterANestedObject_*` d'`ImplicitHealingGoldenTests` (documenten el comportament actual).
- **Gravetat**: mitjana-alta (pèrdua total d'un fitxer; les escriptures atòmiques fan poc probable el truncament).

## `Initialize(GetAll())` sense còpia buidaria transaccions i portfolio

- **Què**: `InMemoryTransactionRepository` i `InMemoryPortfolioRepository` retornen la llista interna, i `Initialize` la buida abans de copiar-hi l'argument. Passar al `Composite*` el seu propi `GetAll()` sense `ToList()` deixaria memòria i fitxer buits. Cap crida actual d'Api ni d'Application ho fa; detectat llegint el codi, sense test.
- **On**: `InMemoryTransactionRepository`, `InMemoryPortfolioRepository` i els `Composite*` corresponents (Core).
- **Com reproduir-lo**: `repo.Initialize(repo.GetAll())` sobre un `CompositeTransactionRepository` amb files.
- **Gravetat**: baixa avui (latent), però la conseqüència seria pèrdua total.
