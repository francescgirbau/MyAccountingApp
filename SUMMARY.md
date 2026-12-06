# MyAccountingApp

Personal finance tracking app. Import bank CSV + broker statements, FIFO cost basis, annual summaries, full CRUD via Blazor WASM UI.

## Tech Stack
- **Backend**: .NET 9 Minimal API (C#)
- **Frontend**: Blazor WASM (MudBlazor 9.6.0)
- **Data**: JSON files (`data/transactions.json`, `data/portfolio.json`, `data/conversions.json`)
- **Infrastructure**: Docker multi-stage (WASM served from API `wwwroot/`)

## Architecture (layer map)

```
MyAccountingApp.Domain      → Entities, ValueObjects, Enums, Interfaces (no I/O, no HTTP)
MyAccountingApp.Application  → Services (conversions, import, portfolio, summary), DTOs, orchestration
MyAccountingApp.Core         → Infrastructure implementations
│   Core/Persistence         → JSON + in-memory repositories (namespaces MyAccountingApp.Core.Persistence)
│   Core/Http                → Currency (Frankfurter, ExchangeRateHost) + Market (Yahoo) clients
│   Core/Imports             → IBKR / Degiro / Revolut / AbnAmro / Cobas / MyInvestor / SelfBank (funds) parsers + Common CSV helpers
│   Core/DTOs, Core/Models   → Response DTOs and IBKR record models
MyAccountingApp.Api          → Minimal API endpoints (Endpoints/), DI wiring, pipeline, startup sync
MyAccountingApp.ConsoleApp   → Manual CLI entry point (imports, conversions)
MyAccountingApp.Web          → Blazor WASM UI (MudBlazor pages)
tests/                       → xUnit suites: Domain.Tests, Application.Tests, Core.Tests, Api.Tests
```

Rules of thumb: Domain has no external dependencies; Application depends only on Domain + interfaces; Core holds all concrete I/O and third-party calls; Api is the composition root. Tests of Application use fakes from `MyAccountingApp.TestUtilities` (no JSON repositories, no real HTTP).

## Key Features
- **Import**: Bank CSV + broker statements + investment fund statements (Cobas, MyInvestor) via folder scan or file upload (`POST /api/import/upload`). Cobas funds are mapped to asset transactions: `Suscripción`/`Traspaso de entrada` → Buy, `Reembolso`/`Traspaso de salida` → Sell, quantity = fractional `Participaciones` (symbol per share class, e.g. `COBAS_INTERNACIONAL_D`). MyInvestor account files become cash transactions (expense/income/transfer); MyInvestor fund order files become asset transactions with ISIN symbols and fractional participations. SelfBank account files become cash transactions; SelfBank fund movement files become asset transactions with normalized fund-name symbols (e.g. `SIGMA_INTERNACIONAL_A`)
- **Transactions**: List with filters (year, category, search), sorting, pagination; full CRUD (create/edit/delete)
- **Accounts** (`/accounts`): accounts (bank, funds, broker, crypto, property, liability; ownership %) and source rules that assign imported data to them by file name. The assignment is computed on reading, never stored on rows. The page lists accounts, rules (editable: pattern and account; moved up/down, because the first rule that matches wins) and the sources still without an account, which can be assigned in one click (the pattern can be widened, e.g. `ABN_*.csv`). The Transactions list shows each row's account. Cash and Brokerage accounts also have a balances panel (balances icon in the row): the cash by currency (the last real balance of each currency, its value in EUR and the day of the data, with the total), the real balance, the calculated one, the day of the last balance, and the list of balance checkpoints with a ✓ / ✗ mark when the transactions add up to each one. A **Brokerage** account (PAT-6B) keeps the real balance only: no calculated balance, no difference and no ✓ / ✗ (the panel says so); its balances come from the files (Degiro `Account.csv`, IBKR annual statement) or are typed in by hand (Trade Republic). Properties, liabilities and crypto accounts have a values panel (values icon in the row): the value today, "your share" (value × ownership %), the same two in EUR, and the values typed in with a day and a note (WOZ, jaaroverzicht), each kept until the next one; a crypto account's `currency` is the coin (`BTC`, `ADA`) and what it keeps is the **quantity of coins** (Ledger, Yoroi, Coinbase), entered by hand with a day; the cash panel shows the value of the account in EUR too; a liability can follow a loan of the Loans page (`loanId`), and then its value is the capital still outstanding on each day and nothing is typed in. `AccountValuationService` answers what any account is worth on a day, in its currency and in EUR (Cash, Property, Liability, Crypto, and, since PAT-6A, Funds and Brokerage, whose value is the sum of their open positions, plus, for a Brokerage account since PAT-6B, its cash: see Net worth). A **Cash** or **Brokerage** account is worth, **per currency** with balances, the last real balance up to the day converted to EUR at the rate of the day (PAT-6B); a currency without a rate does not add up and says so in its own line (`CashBalances`), the rest still counts, and a balance of zero needs no rate. The EUR value converts at the rate of the day of the valuation (the quantity or balance holds from its last entry, but the price and the exchange rate are those of the day asked: the exact rate or the one up to 5 days before); without a rate it is `null` with the reason `NoFxRate`, never a 0. The net worth built on these values is the **Net worth** page
- **Net worth** (`/net-worth`, first entry of the menu): what is owned minus what is owed today, in EUR, from the own share (`OwnShareEur`) of every account that is not closed (`NetWorthQuery`, on top of `AccountValuationService` and the portfolio overview). A big total, then one section per class in this order: Cash, Investments, Crypto, Property, Debts; each with its total in EUR and its % over the assets (debts too, over the total of the assets). Each account shows its value in its own currency (coins for crypto), its share in EUR and the **day of its data**, flagged with a warning icon ("Data from N days ago") when older than 45 days. An account with no value or no exchange rate is listed with the reason and does not add up. Investments (PAT-6A): one line per Funds and Brokerage account that is not closed, plus, when there are positions that no such account counts, the line **Investments without an account**, so nothing is lost. A lot belongs to an account by the rule of its `source` (the same rule as transactions); the account is worth its open positions (FIFO over its own lots, the same calculation and prices as the portfolio overview, so two accounts with the same symbol each keep their own quantity) × the market price in EUR, and a position without a price is valued **at cost** and counted (the detail marks it). The line without an account groups the lots with no rule or with a rule to another kind of account or to a closed one. Clicking a line (or its arrow) opens the detail: symbol, quantity, value in EUR and whether it is at market price or at cost; the open option contracts of the account are said but not counted (options have no market price). Warnings say how many positions are at cost, and link to Accounts when there are investments without an account. A Brokerage account is worth its **cash plus its positions** (PAT-6B): the cash of each currency (the last real balance of the account up to today, converted to EUR) is shown in the detail above the positions, and a warning icon on the line says when some currency has no exchange rate and is not counted. Cash accounts (Revolut with EUR and USD, for instance) also count every currency they hold, and their detail lists the cash per currency. The data day of an investment line is the older of the day of the latest price and that of the newest cash balance; of a Cash account, the newest of its balances. Only today has a value: for another `asOf` the investment accounts say "Only available today" (and are not counted as accounts that do not add up) A warning at the top links to Accounts when active accounts do not add up or have old data. Only today has a value for the investments: for another `asOf` the line says "Only available today"
- **Asset Transactions**: CRUD with Symbol, Quantity, Type fields
- **Portfolio**: Positions table with expandable open lots, realized/unrealized P&L, coloring
- **Annual Summary**: `GET /api/summary` and `GET /api/summary/{year}`
- **Conversions**: Currency rate caching (Frankfurter by default, exchangerate.host optional). Timeseries fetch, lazy per-day lookups with stale fallback, pending queue for dates that could not be fetched, startup gap sync and status endpoint. Cryptocurrencies (BTC, ADA) are quoted by CoinGecko, one coin per currency (`CurrencyApi:CoinGeckoCoins`), and travel in the same daily record as the fiat quotes (`EURBTC`, `EURADA` = coins per EUR). A day cached before a coin was added keeps no quote for it until the range is synced again (`POST /api/conversions/sync`).
- **Market Prices**: Yahoo Finance integration via `IMarketPriceService`
- **Position Engine**: FIFO cost basis, P&L calculation

## API Endpoints
| Method | Path | Description |
|--------|------|-------------|
| GET | `/api/transactions` | List all transactions; each carries `accountName` (the account of the first source rule that matches its `source`, or null) |
| POST | `/api/transactions` | Create transaction |
| PUT | `/api/transactions/{id}` | Update transaction |
| DELETE | `/api/transactions/{id}` | Delete transaction |
| PATCH | `/api/transactions/batch` | Bulk update: `{ids: [...], patch: {category}}` → `{requested, updated, failures}` (best-effort) |
| GET | `/api/asset-transactions` | List asset transactions |
| POST | `/api/asset-transactions` | Create asset transaction |
| PUT | `/api/asset-transactions/{id}` | Update asset transaction |
| DELETE | `/api/asset-transactions/{id}` | Delete asset transaction |
| PATCH | `/api/asset-transactions/batch` | Bulk update: `{ids: [...], patch: {symbol}}` → `{requested, updated, failures}` (best-effort) |
| GET | `/api/option-transactions` | List option transactions |
| GET | `/api/option-transactions/{symbol}` | List option transactions by symbol |
| PUT | `/api/option-transactions/{id}` | Update option transaction |
| DELETE | `/api/option-transactions/{id}` | Delete option transaction |
| PATCH | `/api/option-transactions/batch` | Bulk update: `{ids: [...], patch: {symbol}}` → `{requested, updated, failures}` (best-effort) |
| GET | `/api/portfolio` | Portfolio positions |
| GET | `/api/conversions` | Currency conversions (timeseries lookups) |
| GET | `/api/conversions?date=YYYY-MM-DD` | Single conversion, fetched on demand and cached (stale fallback when the provider fails or quota is exhausted) |
| GET | `/api/conversions/status` | Provider, cached day count, last cached date, pending queue size |
| GET | `/api/conversions/quota` | Quota usage, safety margin, availability period, pending queue size |
| POST | `/api/conversions/sync` | Backfill a date range in one request `{from, to}` |
| POST | `/api/conversions/process-pending` | Retry dates in the pending queue |
| GET | `/api/summary` | Annual summaries |
| GET | `/api/accounts` | List accounts |
| POST | `/api/accounts` | Create account `{name, kind, currency, institution?, ownershipPercent = 100, openedOn?, closedOn?, notes?, loanId?}`; `kind` = Cash, Funds, Brokerage, Crypto, Property, Liability. `loanId` links a Liability to a loan you owe (`Borrowed`, same currency) of the Loans module. `400` for an invalid field or a loan that cannot be linked |
| PUT | `/api/accounts/{id}` | Replace the fields of an account (set `closedOn` to close it). `404` if unknown |
| DELETE | `/api/accounts/{id}` | Delete an account. `409` with an explanation while rules or data are assigned to it; `404` if unknown |
| GET | `/api/accounts/rules` | List the source rules, in order of precedence |
| POST | `/api/accounts/rules` | Create a rule `{pattern, accountId}`: `*` and `?` wildcards over a row's `source`, case ignored; the first rule that matches decides the account. `400` for an empty pattern or an unknown account |
| PUT | `/api/accounts/rules/{id}` | Replace a rule's pattern and account. `404` if unknown |
| PUT | `/api/accounts/rules/order` | Change the order of precedence: body `{ruleIds: [...]}` with every existing rule exactly once, the first one wins. Returns the rules in the new order; `400` if the list repeats, misses or invents a rule (nothing changes). The order is the order of the `Rules` array of `accounts.json` |
| DELETE | `/api/accounts/rules/{id}` | Delete a rule (its data becomes unassigned; nothing stored on rows changes) |
| GET | `/api/accounts/{id}/balances` | Balances of a cash or brokerage account today: `{accountId, asOf, balances: [{currency, realAmount, realDate, calculatedAmount}], checkpoints: [{id, date, amount, currency, origin, sourceRef, note, calculatedAmount, difference, matches}]}`. Real = last checkpoint up to the day; calculated = oldest checkpoint of the currency (the anchor) + the transactions of the account after it, up to the day (none without an anchor); matches = difference below 0.01. For a Brokerage account (PAT-6B) there is no calculated balance: `calculatedAmount`, `difference` and `matches` are `null`. `404` if the account is unknown |
| POST | `/api/accounts/{id}/balances` | Create a manual checkpoint `{date, amount, currency, note?}`. Cash and Brokerage accounts keep balances in any currency (PAT-6B); a Property, a Liability or a Crypto account keeps values typed in (for Crypto, the quantity of coins), in the currency of the account (PAT-3, PAT-4). `400` for an invalid field, a kind that keeps none (Funds), a Liability that follows a loan, another currency than the account's (Property, Liability, Crypto) or a second manual checkpoint on the same day and currency; `404` if the account is unknown |
| GET | `/api/accounts/{id}/value?asOf=` | What the account is worth at the end of a day (today by default), whatever its kind: `{accountId, date, currency, value, asOf, ownShare, sign, source, valueEur, ownShareEur, eurReason}`. `value` is in the currency of the account (for Crypto, a quantity of coins) and never carries the sign (`sign` is -1 for a Liability); `ownShare` = value × ownership % / 100; `valueEur` / `ownShareEur` are the same two in EUR at the rate of the day asked, `date` (exact or up to 5 days before; not the day of `asOf`), `null` when there is no value or, with a value, no rate (`eurReason` = `NoFxRate`); `asOf` is the day of the data behind it; `source` = `checkpoint` (last balance or value up to the day), `loan` (outstanding capital of the linked loan), `positions` (Funds and Brokerage, today only: the sum in EUR of the open positions of the account, plus, for Brokerage, its cash, so `currency` is `EUR` whatever the account's; `asOf` is the older of the day of the latest price and the newest cash balance; the response also carries `positions: [{symbol, quantity, currency, valueEur, atCost}]` and `openOptionCount`) or `none` (`value`, `asOf` and `ownShare` are null: no data up to the day, or a Funds/Brokerage account on a day that is not today). Cash and Brokerage accounts also carry `cashBalances: [{currency, amount, asOf, valueEur, ownShareEur, reason}]`, the last real balance of each currency up to the day (`reason` = `NoFxRate` when that currency has no rate: `valueEur` is null and it does not add up; `eurReason` of the account is only set when none of them converts); for a Cash account `value` is the balance in the currency of the account (null when it has none) and `valueEur` the sum of every currency. `404` if the account is unknown |
| GET | `/api/accounts/{id}/values` | A Property, a Liability or a Crypto account today: `{accountId, valuation, loanId, loanName, entries: [{id, date, amount, currency, note}]}`, the entries newest first (none while it follows a loan). `400` for another kind; `404` if unknown |
| GET | `/api/net-worth?asOf=` | The net worth at the end of a day (today by default): `{asOf, netWorthEur, assetsEur, liabilitiesEur, classes: [{key, sign, totalEur, percentOfAssets, lines: [{accountId, name, kind, currency, ownershipPercent, value, ownShareEur, asOf, ageDays, isStale, reason}]}], investments, notCountedAccountCount, staleAccountCount, staleAfterDays}`. Classes always come as `Cash`, `Investments`, `Crypto`, `Property`, `Liability`; `totalEur` is positive (debts too, `sign` -1) and `netWorthEur = assetsEur - liabilitiesEur`. Closed accounts (`closedOn` up to the day) and those not opened yet are left out. `reason` = `NoValue`, `NoFxRate` or `OnlyAvailableToday` (the line does not add up); `isStale` = data older than 45 days. `investments` = `{marketValueEur, atCostEur, positionsAtCost, positionsWithoutValue}` over every investment line, and is null when the day is not today. The lines of the Funds and Brokerage accounts (and the one without an account, `accountId` null, `name` "Investments without an account", `kind` "Investments") also carry `positions` (`[{symbol, quantity, currency, valueEur, atCost}]`; `valueEur` null = no price and no rate: it does not add up) and `openOptionCount`; their values are in EUR. The lines of the Cash and Brokerage accounts also carry `cashBalances` (`[{currency, amount, asOf, valueEur, ownShareEur, reason}]`) |
| PUT | `/api/balances/{id}` | Replace a manual checkpoint (`400` for one read from a file); `404` if unknown |
| DELETE | `/api/balances/{id}` | Delete a checkpoint (any origin); `404` if unknown |
| GET | `/api/accounts/unassigned-sources` | Each distinct `source` of transactions, lots and options that no rule covers: `{source, rowCount, firstDate, lastDate}` |
| POST | `/api/import` | Folder import |
| POST | `/api/import/upload` | CSV file upload. Cash rows already stored are not added again (compared by day, absolute amount, currency and normalized description, as a multiset within the file's account, or its source when it has none); the response carries `files`: for each file with cash rows `{source, new, existing}`. It also carries `balances`: for each ABN AMRO / Revolut / Degiro (`Account.csv`) / IBKR (annual statement) file, the balance checkpoints it stores (`{file, status, accountName, readings, new, existing, firstDate, lastDate}`; `status` = `Ready`, `NoAccount` when no source rule covers the file, `NotCash` (the account is neither Cash nor Brokerage), `NoBalances`) |
| POST | `/api/import/upload/preview` | Same pipeline, nothing stored; `files` says how many rows would be new and how many already exist; `balances.new` is how many checkpoints would be stored |
| POST | `/api/import/balances/preview` | Balances only: reads the balances of one ABN AMRO, Revolut, Degiro or IBKR file (multipart `file`) and returns what it would store, as the `balances` entry above. Degiro: the `Saldo` column (the currency is the column before), the last balance of each day and currency; IBKR: the `Ending Cash` row of each currency of the `Cash Report` (not the base currency summary), dated at the end of the `Period` of the statement. `400` if the format carries no balance |
| POST | `/api/import/balances/upload` | Balances only: stores the checkpoints the file carries that are not stored yet (same account, currency, day and origin = same checkpoint). Never adds or changes a transaction |
| POST | `/api/data-quality/transfer-matches/recalculate` | Re-run transfer matching (idempotent, read-only since the matching no longer re-categorizes). Response: `{transferCount, matchedPairs, unmatchedTransfers, changedTransactions, calculatedAtUtc}` (`changedTransactions` is always `0`). Returns `401` while the vault is locked |

## Persistence
- **JSON files** mounted as Docker volumes (`./data:/app/data`)
  - `data/transactions.json` — transactions
  - `data/portfolio.json` — asset transactions (portfolio)
  - `data/conversions.json` — cached conversion rates
  - `data/api_quota.json` — API quota usage per period (exchangerate.host only)
  - `data/pending_conversions.json` — dates waiting for quota to be available
  - `data/accounts.json` — accounts and the rules assigning sources to them
  - `data/balances.json` — balance checkpoints of the cash and brokerage accounts and the values typed in for properties and liabilities
- Atomic writes: write to `.tmp`, then `File.Move` (prevents corruption)
- Unreadable files are never treated as empty: truncated transactions/portfolio/market quotes are repaired after keeping a `<file>.corrupte-<timestamp>` copy; otherwise the repository is blocked and the API answers 503 naming the file (docs/MIGRATION.md)
- Deduplication: `GetAll()` removes duplicate IDs on read
- **Data directory**: `Storage:DataDirectory` (default `data` under the API content root; Development points to the repository root `data/`)

## Running
```bash
docker compose up --build -d
```
- Container: `myaccountingapp-api`
- URL: `http://localhost:8080`
- Swagger: `http://localhost:8080/swagger`
- Logs: mounted to `./logs/` (Serilog, 7-day retention)

## Security model (vault + localhost-first)
- **Feature flag**: `Vault:Enabled` in `appsettings.json`. It is `true` in every environment, Development included. Setting it to `false` is only accepted in Development: the vault is off, data is stored plaintext, and no Setup/Unlock screens appear.
- **Encrypted at rest**: financial data is stored as `data/*.json.enc` (AES-GCM, 256-bit key derived with PBKDF2-SHA256). A reader with filesystem access cannot read the data without the password.
- **Unlock required**: on first run the UI asks to create a vault (**Setup**, password ≥ 12 chars); after that, every start requires **Unlock**. While the vault is locked, all `/api/*` endpoints (except `/api/health` and `/api/auth/*`) return **401** and the UI shows the unlock screen: a single HTTP handler (`VaultUnauthorizedHandler`) sends any 401 to `/unlock?returnUrl=…` without showing an error on the page, and unlocking returns to the page the user was on.
- **Encrypted backups (BAK-1)**: while the vault is unlocked, `Download full backup` (`GET /api/backup`) produces `myaccounting-backup-YYYYMMDD-HHmm.bin`, encrypted with the vault key (`application/octet-stream`). It holds every fact (format version 2): transactions, asset transactions, options, loans, loan movements, accounts, rules and balance checkpoints; derived data (conversions, pending queue, quota, market quotes) is left out. **With the vault locked or disabled there is no backup: `409` with a clear error, never a clear-text file** (a locked initialized vault already answers `401`). `Restore backup` (`POST /api/backup`, confirmed in a dialog) accepts version 2 (replaces every section) and version 1 (no `version` property; replaces only transactions, asset transactions and options and leaves the rest untouched), plus older plaintext `.json` backups.
- **Restore safety**: the whole file is validated before anything is written; every file to replace is read first (an unreadable one answers `503` and nothing changes); then the current stored files are copied byte for byte to `data/backups/pre-restore-YYYYMMDD-HHmmss/` (never deleted by the app; the response's `previousCopy` and `message` say where) and each file is replaced atomically by its repository.
- **Plaintext only in memory**: decrypted data lives in RAM only while unlocked; locking the vault clears both the derived key and the in-memory repositories.
- **No password recovery**: if you forget the vault password and have no backup, the data is unrecoverable (by design).
- **Migration**: on first unlock after upgrading, existing plaintext `data/*.json` files are encrypted in place and a `*.json.bak` copy is left behind — delete the `.bak` files once you have confirmed the migration worked (`.bak` files are plaintext, warned about in Settings → Security).
- **Localhost-first**: the Docker port is bound to `127.0.0.1` only (`docker-compose.yml`). **Do not publish port 8080 beyond localhost** (no `0.0.0.0`/LAN/VPN): anyone who can reach the port can attempt to unlock the vault.
- **No cross-origin writes**: any `/api/*` request other than `GET`/`HEAD`/`OPTIONS` returns **403** when its `Origin` is not the API's own scheme + host + port, or its `Sec-Fetch-Site` is neither `same-origin` nor `none` (`CrossOriginWritePolicy`). This covers the "simple" POSTs a foreign page can send without a preflight, which CORS does not stop. Clients that send neither header (curl, scripts) are accepted. Not covered: `GET` endpoints that fill the FX / price caches on demand.
- **Host allowlist**: `AllowedHosts` is `localhost;127.0.0.1`; any other `Host` gets **400**, which closes DNS rebinding. Reaching the API under another name means adding that name there.
- **Threat model**: a sibling/colleague with the same OS session who opens the browser on this machine can interact with the UI, but cannot read the data on disk. The remaining surface is the machine itself: while unlocked, a process running under the same user could read the plaintext from RAM. Single-user local app by design.

## How to run without CURRENCY_API_KEY
Frankfurter is the default provider and requires **no key, no account, no quota**. Just run the API/ConsoleApp as-is.
`CURRENCY_API_KEY` is only needed when `CurrencyApi:Provider` is set to `ExchangeRateHost`.

## Vault configuration rules
- `Vault:Enabled` is **true** both in `appsettings.json` and in `appsettings.Development.json`, so local dev works on the encrypted data and needs **Unlock**.
- The API **refuses to start** if `Vault:Enabled=false` in any non-Development environment (`VaultStartupPolicy`) — fail closed, no silent plaintext deployments.
- Backup restore order: plaintext JSON is accepted as-is; otherwise (vault unlocked) the body is decrypted with the vault key. Anything else — another vault's `.bin`, corrupted files, a version newer than 2, a missing section — returns `400` with the reason (for another vault's `.bin`: "Backup is neither valid JSON nor a vault-encrypted backup") and **never overwrites** existing data.

## Data Quality workflow (error → rows → fix)
`GET /api/validate` issues now carry actionable context, so the loop is:

```text
Data Quality → View N transactions → filtered + preselected rows → bulk edit / per-row edit → Re-check
```

- Every `ValidationError` includes `entityType`, `entityIds`, optional `symbol` and a `deepLink` (`/transactions?ids=...`, `/asset-transactions?symbol=...`).
- Rule mapping: `DUPLICATE_FINGERPRINT` → all ids of the duplicated group; `UNMATCHED_TRANSFER` → the orphan transfer id; `MISSING_FX` → grouped by date+currency with all affected ids; `FIFO_SHORTFALL` → symbol + all asset ids; `SYMBOL_NO_PRICE` → symbol deep link; `BALANCE_MISMATCH` (warning, one per balance checkpoint the transactions of its account do not add up to: account, currency, day, real, calculated, difference) → the Accounts page; field errors (`Date`, `Description`, …) → the single affected id.
- The Transactions / Asset Transactions pages accept `?ids=` (and `?issue=` for the banner) and preselect the rows so bulk category/symbol edit applies immediately; `?symbol=` filters asset transactions by ticker. A "Clear filter / Back to Data Quality" banner sits on top of the filtered view. The Transactions page also accepts `?categories=DEPOSIT,TRANSFER` (OR semantics, case-insensitive, validated against known categories) and its filter bar supports multi-category selection with OR filtering, a "Clear categories" button, and a caption hinting at the deposits-and-transfers review flow.
```text
Internal cash movement:
  TRANSFER = money leaving one of my accounts
  DEPOSIT  = money arriving in another of my accounts
Matching: TRANSFER ↔ DEPOSIT, same amount/currency, ±3 days, one-to-one.
This is a bookkeeping adjustment, not income/expense.
INVESTMENT / sells are out of scope for this matcher.
```

- The matching rule lives in a single shared helper (`TransferDepositPairing`): Data Quality (`ValidationQuery`) and the recalculate endpoint (`TransferMatchingService`) both use it, so they cannot diverge. Matching is deterministic (sorted by date then id, first-match-wins); a `TRANSFER` without a `DEPOSIT` counterpart within the window is reported as `UNMATCHED_TRANSFER`; an orphan `DEPOSIT` does not generate a warning. `TRANSFER↔TRANSFER` is never a pair.
- The **Recalculate transfer matches** button is quarantined (behind `ShowAdvancedMatching = false` on the Data Quality page — the endpoint still exists for later use). Re-check after category edits is sufficient, since matching no longer re-categorizes anything.

## FX conversions (two-leg operations)

`FX_CONVERSION` is a two-leg operation (Out + In, different currencies), linked by `FxPairId`. It is not income/expense and is not a Revolut TRANSFER↔DEPOSIT (same amount and currency). It represents a real broker currency exchange and keeps the per-currency cash book balanced without touching the income/expense P/L.

- Category `FX_CONVERSION = 9`; legs carry `FxLeg` (Out sells cash, In buys cash), `FxBrokerRate` (quote per base, as reported by the broker CSV) and `FxExternalKey` (broker order id / trade key). `Money` is always positive; direction comes from the leg.
- Invariants (validated by `TransactionValidator` and `FxConversionPairing.ValidatePair`): legs of a pair share `FxPairId`, one Out + one In, different currencies, ≤ 3 days apart, and the broker rate must match the implied rate within ±0.5% (either orientation).
- `FxConversionPairing.Group` reconstructs pairs from the two stored rows; `UnmatchedFxLegs` finds orphan legs → `UNMATCHED_FX` warning (deep link `/transactions?ids=...`).
- `MISSING_FX` is NOT reported for FX legs (they have a real counterpart in the cash book); it still applies to non-EUR DIVIDEND / FEE / WITHHOLDING / EXPENSE / INCOME / INVESTMENT without an official rate.
- Degiro `Cambio de Divisa` (for PR2) and IBKR `Forex` rows (for PR3) import as pairs; `POST /api/transactions/fx` creates a pair manually in one call. Bulk-recategorizing to `FX_CONVERSION` without a pair is rejected.
- Broker rate stays on the pair; official EUR rates stay in `conversions.json` (Frankfurter / mark-to-market). They are different things.
- Summary / dashboard: TRANSFER and DEPOSIT totals are same-currency internal moves only. FX_CONVERSION is shown as its own FX out / FX in / FX net (EUR legs; non-EUR legs appear under their currency in Transactions). FX legs are never added into Transfers or Deposits, and never into income/expense.

## Investing cash flows (IAS 7)

`INVESTMENT = 8` (buy asset) and `DIVESTMENT = 10` (sell asset proceeds) are **not** operating income/expense.

- `IsCashIncome` / `IsCashExpense` exclude both → operating P&L unchanged when you buy/sell.
- `IsInvestingCashFlow` = INVESTMENT | DIVESTMENT (for cash-flow reporting).
- Annual summary / dashboard keep `InvestmentPurchases` / `InvestmentSales` from `AssetTransaction` (Buy/Sell). Do not double-count.
- Financing (loans, mortgage, Berta) is out of scope; those rows stay EXPENSE until manually recategorized.

## Currency Options (`appsettings.json` → `CurrencyApi`)
| Key | Default | Description |
|---|---|---|
| `CurrencyApi:Provider` | `Frankfurter` | Rate provider: `Frankfurter` (no key required) or `ExchangeRateHost` (key required) |
| `CurrencyApi:BaseUrl` | `https://api.frankfurter.dev` | External rate provider |
| `CurrencyApi:ApiKey` | *(from `CURRENCY_API_KEY`)* | Provider API key |
| `CurrencyApi:RequestsLimit` | `100` | Monthly request limit (unlimited for Frankfurter) |
| `CurrencyApi:SafetyMargin` | `10` | Requests reserved as safety margin |
| `CurrencyApi:BackfillDaysOnFirstRun` | `90` | Days backfilled on first run when the repository is empty |
| `CurrencyApi:MaxTimeseriesDays` | `365` | Max days a single timeseries request may cover |
| `CurrencyApi:EnableCrypto` | `true` | Quote the cryptocurrencies through CoinGecko |
| `CurrencyApi:CoinGeckoCoins` | `{ "BTC": "bitcoin", "ADA": "cardano" }` | Cryptocurrency code → CoinGecko coin id; one request per coin on each sync. Add a coin here (and to the `Currencies` enum) to quote it |
| `CurrencyApi:CoinGeckoCoinId` | `bitcoin` | Older setting, still honoured: the coin id of BTC when `CoinGeckoCoins` has no `BTC` entry |
| `CurrencyApi:ExcludeCurrencies` | *(empty)* | Currency codes never requested (e.g. `ADA` to stop quoting it) |

On startup the API backfills the last 90 days if no conversions are stored; otherwise it syncs the gap between the last cached day and yesterday, chunked by `MaxTimeseriesDays`. When the provider fails or the quota is exhausted for a requested date, the date is queued in `pending_conversions.json` and the closest cached conversion is returned marked as **stale**; `POST /api/conversions/process-pending` retries the queue once quota is available again. Quota is consumed only after a successful API response (P0). HTTP calls to the providers use `IHttpClientFactory` with a retry policy for transient failures (408/5xx/timeout, 3 attempts exponential backoff; no retry on 429/4xx so quota errors surface immediately).

## Testing
- **455 tests**, combined coverage above the 80% gate
- `tests/MyAccountingApp.Api.Tests` boots the real API with `WebApplicationFactory<Program>` (in-memory fakes, no external HTTP) and exercises every endpoint group
- CI: GitHub Actions, Release build with `-warnaserror` and StyleCop gate (0 warnings), coverage gate ≥ 80%

## Improvement series P0–P2 (closed, August 2026)
- **P0** (#94–#97): quota consumed only on API success, repository file renames, `CurrencyRateService` naming, docs
- **P1.1–P1.5** (#98–#102): DTO moves, `IHttpClientFactory` for currency clients, `Program.cs` split into DI/pipeline/endpoints, `GetLatestOnOrBefore` fallback, ConsoleApp with Frankfurter default
- **P1.6** (#103): API integration tests with `WebApplicationFactory`
- **P2.1** (#104): Polly retry policy for currency HttpClients
- **P2.2** (#105): Application.Tests freed from JSON repository implementations
- **P2.3a** (#106): Core reorganized into `Persistence` / `Http` / `Imports` folders and namespaces
- **P2.4** (#107): structured logs for the conversion cache/fetch paths
- **P2.5** (this PR): architecture docs and series close

The **P0–P2 technical series is closed**: the repository is in a "stable for product" state. Everything below is product backlog, not technical debt from the initial review.

## Product Roadmap (backlog, not committed)
| ID | Topic | When |
|---|---|---|
| R1 | ~~CoinGecko provider for BTC~~ Done: BTC and ADA via CoinGecko (PAT-4) | — |
| R2 | Extend supported currencies (CZK, PLN, …) | When real transactions require it |
| R3 | Multi-base currency (not only EUR) | If the accounting model demands it |
| R4 | Self-hosted Frankfurter | Volume / air-gap |
| R5 | SQL instead of JSON persistence | If volume or concurrency justifies it |
| R6 | API auth | If exposed beyond localhost |
| R7 | Detailed metrics / health | If deployed 24/7 |

## Known Issues
- WASM browser cache: use Ctrl+F5 or incognito after rebuild
- `data/transactions.json` had duplicates from old corruption recovery (now fixed with dedup)
