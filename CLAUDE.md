# CLAUDE.md — MyAccountingApp

Aplicació de comptabilitat personal: importa extractes de bancs i brokers, els normalitza
i en calcula posicions (FIFO), P&L, resums anuals, préstecs i opcions.
.NET 9 Minimal API + Blazor WASM (MudBlazor) + JSON xifrat (vault).

## Rols

- **Product owner**: Claude Opus (en una altra sessió). Decideix què es fa i per què, escriu
  els tickets i revisa els PRs.
- **Tu (Claude Code, terminal)**: l'enginyer. Implementes el ticket tal com està escrit.
  Si el ticket és ambigu, contradiu aquest fitxer o la constitució d'`ARCHITECTURE.md`,
  **para i pregunta** — no improvisis decisions de producte.
- **Francesc**: el propietari. Fa el merge dels PRs i és l'únic que desbloqueja el vault.

## Abast — una sessió, un ticket

- Treballes NOMÉS en el ticket que t'han donat. Una sessió = un ticket = una branca = un PR.
- Si trobes un bug o una millora fora del ticket: NO l'arreglis, NO obris branca ni sessió nova.
  Afegeix-lo a docs/BACKLOG.md (què, on, com reproduir-lo, gravetat) i esmenta'l al teu resum final.
- Excepció: si el bug impedeix acabar el ticket, para i pregunta.
- Mai encadenis tasques: quan acabis el ticket, para.

## Context i compactació
- El xat és d'un sol ús; la memòria són els fitxers: CLAUDE.md, docs/ i el fitxer del ticket.
- Les decisions de producte vigents són a `docs/DECISIONS.md`: compleix-les com la Constitució. No hi escriguis si el ticket no t'ho demana.
- Els tickets són a `C:\Users\Francesc\source\repos\MyAccountingApp\.po\tickets\<ID>.md` (fora de git; ruta absoluta perquè hi arribis des d'un worktree).
- La carpeta `.po/` és del PO. Hi pots LLEGIR els tickets, però només pots ESCRIURE la secció `## Progrés` del teu ticket.
- Mentre treballes, mantén al final del fitxer del ticket una secció `## Progrés` (passos fets / pendents, branca, PR). Actualitza-la cada vegada que acabis un pas.
- Després d'una compactació, o si dubtes de per on anaves: rellegeix el fitxer del ticket abans de fer res més.
- Quan la sessió s'allargui, compacta amb focus: `/compact conserva el ticket actiu, la branca, els passos pendents i les decisions preses; descarta sortides de build i tests`.
- No llegeixis fitxers grans sencers (logs, data/, import/, csv/). Per explorar molt codi, fes servir un subagent.

## Documents que has de conèixer

- `docs/VISION.md` — principis (simplicitat, lògica financera determinista, JSON).
- `docs/ARCHITECTURE.md` — capes, regles de dependència i la **Constitució** (13 regles). És d'obligat compliment.
- `docs/MIGRATION.md` — com canviar dades persistides sense perdre res.
- `docs/ROADMAP.md` — estat. Afegeix-hi una línia a cada PR que tanqui un ticket.
- `docs/DECISIONS.md` — decisions de producte vigents. D'obligat compliment.
- `docs/BACKLOG.md` — bugs i millores detectats fora d'abast; el PO decideix quan es fan.
- `SUMMARY.md` — mapa funcional i llista d'endpoints. Actualitza'l si afegeixes endpoints.

## Entorn (Windows + PowerShell; el teu shell és Git Bash)

- Build: `dotnet build MyAccountingApp.sln -warnaserror`
- Tests: `dotnet test MyAccountingApp.sln`
- **Gate abans de cada PR (obligatori)**: `bash build/gate.sh` — build Release sense warnings,
  tests i cobertura de línies combinada ≥ 80%. Necessita `reportgenerator`
  (`dotnet tool install -g dotnet-reportgenerator-globaltool --version 5.2.4`).
- API: `dotnet run --project src/MyAccountingApp.Api --launch-profile MyAccountingApp.Api` → http://localhost:5000
  (serveix també el Blazor WASM). En segon pla, i atura-la quan acabis.
- Docker (producció local): `docker compose up --build` → http://127.0.0.1:8080, munta `./data`.

## Dades — regles estrictes

- **L'única font de veritat és `data/*.enc` a l'arrel del repo**, xifrada amb el vault (`data/vault.meta`).
- **Mai** creïs, copiïs ni deixis fitxers de dades en clar (`*.json` de transaccions, portfolio,
  opcions, préstecs…) dins del repo. Mai desactivis el vault per "provar més ràpid".
- **Mai** esborris, sobreescriguis ni "arreglis a mà" res de `data/`. Els canvis de dades
  passen per l'app o per una migració revisada (Constitució 1, 2, 10).
- El vault només es desbloqueja amb la contrasenya de Francesc a `/unlock`. **No la demanis ni
  la guardis enlloc.** Si necessites verificar alguna cosa amb dades reals, deixa l'API engegada
  i demana a Francesc que desbloquegi i comprovi el que calgui (digues exactament què).
- Per a tests fes servir fakes i object mothers de `tests/MyAccountingApp.TestUtilities`, mai dades reals.
- `data/`, `import/`, `csv/`, `logs/` i tots els `*.json` estan al `.gitignore`. No ho canviïs.

## Git i PRs

- `master` està protegit: **mai** push directe. Branca nova des d'`origin/master`
  (`git fetch && git switch -c tipus/nom origin/master`), mai des d'un master local.
- Un ticket = una branca = un PR. Refactors i features en PRs separats (Constitució 4).
- Commits en català, estil convencional: `feat(area): descripció`, `fix(...)`, `refactor(...)`,
  `docs(...)`, `test(...)`, `chore(...)`.
- PR: `gh pr create --base master`. Descripció: què, per què, com s'ha provat, i una llista
  de **comprovacions manuals** per a Francesc si toca UI o dades.
- No facis merge tu. No reescriguis l'historial de branques ja revisades.

## Estil de codi (StyleCop amb -warnaserror)

- Sempre `this.` per a membres d'instància. Tipus explícits (no `var`) com a la resta del codi.
- StyleCop d'aquest repo dona falsos positius amb expressions `with` (SA1101) i és estricte amb
  SA1407/SA1119 (parèntesis): evita `with`, fes servir constructors o tipus mutables interns.
- Una classe pública per fitxer; nom del fitxer = nom del tipus.
- Segueix les convencions Web de `ARCHITECTURE.md`: la pàgina orquestra, els components pinten;
  diàlegs amb `Visible`/`VisibleChanged` i payload tipat; noms de components prefixats per pàgina.

## Lògica financera

- Diners sempre `decimal`, mai `double`/`float`. Cap arrodoniment en càlculs intermedis;
  arrodoneix només en presentar.
- FX: `FxRateResolver` — taxa exacta o l'anterior ≤ 5 dies; més enllà, `ConversionNotAvailableException`.
- Imports idempotents: reimportar el mateix fitxer afegeix zero files (Constitució 11).
- Fets vs derivats: els fets es persisteixen, els derivats (posicions, P&L, cost unitari) es recalculen (Constitució 9, 12).
- Tot canvi de càlcul financer porta tests amb números concrets calculats a mà al test.

## Quan acabis una tasca

Respon amb: branca i enllaç del PR, resultat del gate (tests i % de cobertura),
què has decidit tu que no estava al ticket, i les comprovacions manuals pendents.
