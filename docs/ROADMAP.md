# MyAccountingApp — Roadmap

| # | Title | Status |
|---|---|---|
| 35 | docs: add VISION.md and ROADMAP.md | 🟢 Done |
| 36 | feat: scaffold Minimal API project with healthcheck | 🟢 Done |
| 37 | feat: add GET /transactions endpoint | 🟢 Done |
| 38 | feat: add GET /asset-transactions endpoint | 🟢 Done |
| 39 | feat: add GET /conversions endpoint | 🟢 Done |
| 40 | feat: add POST /import endpoint and extract orchestration | 🟢 Done |
| 41 | feat: add GET /portfolio/{symbol} endpoint (query-time) | 🟢 Done |
| 42 | refactor: add IBrokerImportService interface | 🟢 Done |
| 43 | feat: add validation pipeline with result object | 🟢 Done |
| 44 | test: add property-based tests for FX and UnitaryCost | 🟢 Done |
| 45 | feat: add Frankfurter as default currency provider | 🟢 Done |
| 46 | feat: quota-aware currency rate caching with timeseries sync | 🟢 Done |
| 47 | style: fix StyleCop violations and make the CI gate real | 🟢 Done |
| 48 | feat: currency conversions stabilization (resilience, gap sync, status endpoint) | 🟢 Done |
| R1 | feat: add CoinGecko provider for BTC (and other crypto) | 🟢 Done |
| R2 | feat: add remaining fiat currencies (PLN, DKK, CZK, HUF, NZD, KRW, THB, IDR, MYR, PHP, RON, ISK) | 🟢 Done |
| R3 | feat: multi-base conversion support | 🟢 Done |
| R4 | feat: generic offline queue with background retry | 🟢 Done |
| R5 | feat: self-host Frankfurter-compatible endpoint | 🟢 Done |
| S3 | fix(api): fora la política CORS de Development — cap origen aliè pot llegir l'API local (els POST sense preflight no queden coberts) | 🟢 Done |
| L1 | feat: préstecs amb interessos — repayment desglossat capital + interès | 🟢 Done |
| L2 | feat: editar i esborrar moviments de préstec | 🟢 Done |
| L3 | UI: moviments de préstec en dues taules (Repayments / Interest) amb totals i línia de disbursement | 🟢 Done |
| S4 | fix(api): cap origen aliè pot modificar dades — 403 a les escriptures amb `Origin`/`Sec-Fetch-Site` d'un altre origen i `AllowedHosts` limitat a noms locals (DNS rebinding) | 🟢 Done |
| A1 | docs: reflect current state in VISION.md | 🟢 Done |
| A2 | docs: add ARCHITECTURE.md (target structure + constitution) | 🟢 Done |
| A3 | docs: add MIGRATION.md (data playbook + storage inventory) | 🟢 Done |
| A4 | feat: Contracts project — shared DTOs API ↔ Web (end duplication) | 🟢 Done |
| A5 | test: golden datasets + persistence compatibility tests | 🟢 Done |
| A6 | refactor: move Json\* repositories Core → Infrastructure | ⬜ Pending (only with a driver) |
| Q1 | feat: persist daily market quotes (lazy price cache + audit trail) | 🟢 Done |
| S2 | chore: vault actiu també en Development i ruta de dades única (`Storage:DataDirectory`) | 🟢 Done |
| S5 | fix(api): `dotnet run` i Visual Studio serveixen la UI Blazor des de l'API (static web assets del Web), sense copiar fitxers | 🟢 Done |
| 197–200 | contracts + CI: DTOs únics a `MyAccountingApp.Contracts`, docker restore layer, gate de cobertura que exclo la UI del Web | 🟢 Done |
| 201–209 | refactor(web): split de totes les pàgines grans (DataQuality, Transactions, AssetTransactions, Import, Loans, Options, Settings, Portfolio, Summary) en components reutilitzables + tancament del diàleg de duplicats en resoldre'ls | 🟢 Done |
| 210, 212 | docs(architecture): splitting consolidat al roadmap; tema fosc i motiu de no-virtualització de taules registrats | 🟢 Done |
| 211 | feat(web): dark mode amb selector de tres estats | 🟢 Done |
| 213–219 | feat(web): Portfolio professional — capçalera amb KPIs i refresh únic, taules amb ColGroup i llegenda, colors de P&L visibles, retorn money-weighted i anualitzat, comptador de preus aïllat, gate local a `build/gate.sh` | 🟢 Done |
| 220–224 | fix(ibkr): parsers 2026 correctes, opcions fora del portfolio, tracker d'opcions posició a posició, preview de salut de dades i rebuild quirúrgic (provat i revertit — la base es deixa tal com està) | 🟢 Done |
| 225–227 | feat(web): opcions en dues pàgines reals (transaccions a Movements, posicions a Investments), delete per any a Settings i creació manual d'opcions | 🟢 Done |
| 228 | feat(web): export de les posicions del portfolio a CSV per importar a Investing.com | 🟢 Done |
| S1 | docs: setup del repo per a Claude Code — `CLAUDE.md` i README real | 🟢 Done |
| FX1 | fix: amb el vault actiu, la sync FX d'arrencada i la cua de pendents s'executen en desbloquejar (bloquejat no s'intenta res) i el cache de conversions escriu primer al disc | 🟢 Done |
| S3 | fix(build): `build/gate.sh` funciona a Git Bash sense variables addicionals (rutes `C:/...` per a reportgenerator, sense `grep -P`) | 🟢 Done |
| CONTEXT-1 | docs: regles de context i compactació a `CLAUDE.md` i decisions de producte a `docs/DECISIONS.md` | 🟢 Done |
| REL-2 | fix(portfolio): la procedència (`Source`) dels lots es conserva en recarregar el portfolio i en restaurar una còpia de seguretat | 🟢 Done |
| REL-3 | fix(edicio): editar una transacció, un lot o una opció canvia només els camps del formulari (es conserven `Source`, la parella FX i `NeedsReview`, i la categoria de les opcions) | 🟢 Done |
| REL-4 | fix(persistencia): un fitxer de dades il·legible mai es tracta com a buit (còpia `.corrupte-*` abans de reparar; si no es recupera res, el repositori queda bloquejat i l'API respon 503 amb el nom del fitxer) | 🟢 Done |
| REL-5 | fix(persistencia): peticions simultànies ja no perden escriptures ni fallen llegint (cada fitxer de dades té un únic punt d’exclusió; canvis en bloc, split, importacions i edicions llegeixen i escriuen en una sola operació; una escriptura fallida no altera la memòria) | 🟢 Done |
| REL-6 | fix(cua): robustesa de la cua de pendents (un item en `Processing` d'una passada interrompuda torna a `Pending` a la passada següent; encuar i marcar estats són operacions atòmiques sobre el fitxer; tornar a sol·licitar una data `Failed` amb els intents esgotats la reactiva amb els intents a zero) | 🟢 Done |
| PAT-1 | feat(comptes): definir comptes i regles de font i assignar-hi les dades existents (`accounts.json`, `/api/accounts*`, pàgina Accounts, columna Account a Transactions) | 🟡 PR obert |
| PAT-2 | feat(saldos): saldos dels comptes d'efectiu, calculat contra real (`balances.json`, checkpoints manuals i d'ABN AMRO/Revolut en importar, acció «Importar només saldos», avís `BALANCE_MISMATCH` a Data Quality, panell de saldos a Accounts) | 🟡 PR obert |
| PAT-3 | feat(valors): valors del pis, la hipoteca i el préstec del pare (`Account.LoanId`, valors manuals amb data i nota reaprofitant els checkpoints, servei `AccountValuationService` que dona el valor de qualsevol compte a una data, `GET /api/accounts/{id}/value`, panell Values i selector de préstec a Accounts) | 🟡 PR obert |
| PAT-4 | feat(valor-eur): valor en EUR de tots els comptes i cripto en custòdia pròpia (ADA a CoinGecko amb `CurrencyApi:CoinGeckoCoins`, `Currencies.ADA`, comptes `Crypto` amb la quantitat de monedes a mà com a checkpoints, `ValueEur`/`OwnShareEur`/`EurReason` a `AccountValuationService`, panell de quantitats i EUR a Accounts) | 🟡 PR obert |
| PAT-2B | fix(importadors): el sentit de les transferències el decideix el signe de l'import (negatiu → `TRANSFER`, positiu → `DEPOSIT`) a ABN AMRO, MyInvestor, SelfBank, Degiro i els CSV genèrics; les dades ja importades no es toquen (es corregiran amb la recàrrega final, REF-1) | 🟡 PR obert |
| PAT-5 | feat(patrimoni): pantalla Net worth (`/net-worth`, `GET /api/net-worth?asOf=`): patrimoni net en EUR a data d'avui, per classe (Cash, Investments, Crypto, Property, Debts) i per compte amb la data de les dades i l'avís de dades antigues (> 45 dies) o comptes que no sumen; la línia d'Inversions és provisional (valor de mercat del portfolio, posicions sense preu al cost) | 🟡 PR obert |
| UI-2 | fix(usabilitat): 401 → `/unlock` sense error i tornada a la pàgina d'origen (un sol handler); noms dels mesos al filtre de Transactions (i anys a Reports: variable de bucle capturada); regles de compte editables i reordenables (`PUT /api/accounts/rules/order`, ordre = ordre de l'array, compatible amb fitxers antics); scroll automàtic al preview d'Import i avís que diu on és el botó | 🟡 PR obert |
| PAT-6A | feat(inversions): inversions per compte a Net worth (`AccountValuationService` valora `Funds`/`Brokerage` amb font `positions`: FIFO dels lots de les fonts del compte × preu de mercat en EUR, o al cost sense preu; `GET /api/accounts/{id}/value` en porta les posicions; una línia per compte i la línia «Investments without an account» amb tot el que cap compte no compta; detall de posicions clicant la línia; `PortfolioOverviewQuery` accepta un filtre de lots; la línia provisional de PAT-5 desapareix) | 🟡 PR obert |
| PAT-6B | feat(efectiu-brokers): efectiu dins dels brokers i saldos en diverses monedes (`BalanceCsvReader` llegeix el `Saldo` de Degiro i l'`Ending Cash` per moneda d'IBKR amb la data del final del `Period`; els comptes `Brokerage` accepten saldos manuals i de fitxer sense calculat ni reconciliació; `AccountValuationService` valora `Cash` amb l'últim saldo de cada moneda en EUR i `Brokerage` = efectiu + posicions, amb `CashBalances` i el motiu `NoFxRate` per moneda; panell de saldos per a Brokerage i detall d'efectiu a Net worth) | 🟡 PR obert |
| IMP-1 | fix(importacio): importar efectiu és idempotent (empremta dia + import absolut + moneda + descripció normalitzada, comparada com a multiconjunt amb les files del mateix compte o `Source`; `CashImportLedger`; la previsualització diu per fitxer quantes files són noves i quantes ja existeixen; Constitució 11 ja és certa per a l'efectiu) | 🟡 PR obert |
| BAK-1 | feat(backup): còpia de seguretat completa i restauració segura (format v2 amb transaccions, lots, opcions, préstecs i moviments, comptes i regles, checkpoints; sempre xifrada, sense vault desbloquejat no n'hi ha; la restauració accepta v1 i v2, valida el fitxer sencer, copia els fitxers actuals a `data/backups/pre-restore-…` abans d'escriure i respecta REL-4/REL-5; Settings: "Download full backup" / "Restore backup" amb confirmació) | 🟡 PR obert |

## Llegenda

- 🟢 Done
- 🟡 In Progress
- ⬜ Pending

## Properes passes

- **A6 — Moure els repositoris `Json*` de Core a Infrastructure**: només amb un driver concret que ho justifiqui.

## Pendents operatius (fora del codi)

- **Opcions IBKR 2026**: quan es descarregui el fitxer anual, crear-hi les 7 potes obertes que falten (totes ja expirades) i revisar-lo en sola lectura.
- ~~**Vault bloquejat**: neteja del 401 sorollós~~ — fet (UI-2): el handler HTTP porta qualsevol 401 a `/unlock?returnUrl=…` sense errors.
- **IBKR legacy 2022–2025**: replantejar l'execució del fix (deixar-ho com està i importar només 2026, o esborrar i re-importar des de Settings).
