# MyAccountingApp — Data & Migration Playbook

How to evolve the codebase without ever risking the real data.
Companion to `docs/ARCHITECTURE.md` (target & rules) and `docs/VISION.md` (why).

---

## The one rule

> **Any version of the app must be able to load the data written by any previous version.**

Everything below serves that rule.

---

## Storage inventory (verified 2026-09)

**Location & encryption**

- User data lives in `data/` (mounted at `/app/data` in Docker). **Never touch live files directly** — the user keeps their own copies and only edits through the app (or explicit, approved one-off scripts).
- Files are encrypted at rest by `VaultService` (AES-GCM, key derived from the passphrase, unlock verifier) via `EncryptedJsonFileStorage`. `DisabledVaultService` is used only if the vault is explicitly turned off in Development (on by default everywhere).
- The data directory is `Storage:DataDirectory`, resolved to an absolute path (relative values hang from the API content root): `<content root>/data` by default (`/app/data` in Docker), the repository root `data/` in Development. The API logs it at startup, and warns if it is missing or has no `vault.meta`; in Development you unlock the same real vault.
- Repositories are **whole-document rewrites**: `AddOrUpdate`/`Delete` read all rows, modify, rewrite the full file. There is no incremental/append path.

**Files** (`data/`), backed by `src/MyAccountingApp.Core/Persistence/Repositories/`:

| File | Repository | Notes |
|---|---|---|
| `transactions.json` | `CompositeTransactionRepository` (memory cache + JSON) | Also: `JsonTransactionRepository` |
| `portfolio.json` | `CompositePortfolioRepository` | Asset lots |
| `options.json` | `JsonOptionTransactionRepository` | |
| `accounts.json` | `JsonAccountRepository` | Accounts + source rules in one document (`{ "Accounts": [...], "Rules": [...] }`, enums as text). An account may carry `LoanId` (PAT-3, optional, additive): the `Loan` of `loans.json` a `Liability` follows; absent in files written before it and read as no loan, written as `null`. The order of the `Rules` array is the order of precedence (the first rule that matches wins) and the only place it is stored: UI-2 lets the user reorder rules by rewriting the array, with no new field, so files written before it read exactly as they were. Absent until the first account is created. Rows are never rewritten by it: the account of a row is computed on reading |
| `balances.json` | `JsonBalanceRepository` | Balance checkpoints (PAT-2): a plain list of `{ Id, AccountId, Date, Amount, Currency, Origin, SourceRef?, Note? }`, `Origin` as text (`Csv` / `Manual`). Absent until the first checkpoint is saved. Checkpoints are facts; the calculated balance is derived and never stored. Since PAT-3 the same file also holds the values of `Property` and `Liability` accounts (`Origin = Manual`, `Note` = "WOZ 2026"…, as the document reads, without the ownership percent); the value on a day is the last one up to it and is derived, never stored. A liability linked to a loan stores no value: the outstanding capital is derived from `loans.json` and `loan-movements.json`. A `Csv` checkpoint is identified by account + currency + day, so reading the same file again stores nothing new |
| `loans.json` | `JsonLoanRepository` | |
| `loan-movements.json` | `JsonLoanMovementRepository` | |
| `conversions.json` | `CompositeConversionRepository` | FX quote cache, rebuildable. PAT-4 adds the `ADA` quote next to `BTC` (new `Currencies` member, additive: older days simply have none, and `POST /api/conversions/sync` over a range fills it in) |
| `pending_conversions.json` | `JsonPendingWorkRepository` | Offline/retry queue |
| `api_quota.json` | `JsonApiQuotaRepository` | Provider quota counter |
| `market_quotes.json` | `JsonMarketQuoteRepository` | Daily market prices (lazy cache: one per symbol+day, auditable, rebuilt on fetch) |

**Composite repositories** keep an in-memory copy as the read path and the JSON as the write path.
When the vault is locked at startup the memory cache stays empty until unlock → `Reload()`.

**Serialization**

- `System.Text.Json`, `PropertyNameCaseInsensitive`, `JsonStringEnumConverter` (enums serialized as strings), `WriteIndented`.
- Adding a new optional property or a new enum member is **backward compatible** — the preferred way to evolve.

**Implicit healing today (catalogued, keep or change consciously)**

- `JsonTransactionRepository.GetAll()` deduplicates by `Transaction.Id` on load (keeps the last occurrence) and rewrites the file when it finds duplicates.
- `JsonMarketQuoteRepository.GetAll()` deduplicates by symbol + day (keeps the newest).

**Unreadable files (same rule for the 11 repositories, `Core/Persistence/DataFile.cs`)**

- A file that **does not exist** is an empty collection (or the default quota).
- A file that **exists but cannot be interpreted** is never taken for an empty one. That includes an empty or zero-filled file, `null`, the wrong JSON shape, a row the domain rejects and a damaged ciphertext (the vault is unlocked, so the password is right).
  - Truncated `transactions`, `portfolio` and `market_quotes` files with complete rows are repaired (keep up to the last `}` + close the array). Before rewriting, the original is copied next to it as `<file>.corrupte-<yyyyMMddHHmmss>` (byte for byte, encrypted if it was; `-2`, `-3`… on a clash) and a warning logs the file name and the rows recovered.
  - Otherwise `DataFileUnreadableException` is thrown. Every write reads first, `Initialize`/`Save` included, so nothing can overwrite the file. A composite repository whose load failed throws on every access and retries, so it recovers as soon as the file can be read.
- The API answers **503** with `{ error, type, file }`. Unlocking the vault still succeeds: only the requests needing that file fail. Operations writing several files (import, backup restore, deletion by year, loan creation and deletion) read them first.

**Backup file (BAK-1, `GET`/`POST /api/backup`)**

- Not a data file: the downloadable envelope, always encrypted with the vault. JSON object, enums as text, every section a list of the same rows the data files hold (same row shapes, names are `camelCase` at the top level only).
- **Version 2** (`"version": 2`): `transactions`, `assetTransactions`, `optionTransactions`, `loans`, `loanMovements`, `accounts`, `rules`, `balanceCheckpoints`; all eight lists are required. `accounts` and `rules` are the two halves of `accounts.json`; `balanceCheckpoints` is `balances.json` (so it also carries the values of properties and liabilities). Not included, because they are derived or rebuildable: `conversions.json`, `pending_conversions.json`, `api_quota.json`, `market_quotes.json`.
- **Version 1** (no `version` property, written until BAK-1): `transactions` (required), `assetTransactions`, `optionTransactions`. Still restored; a restore of it replaces those three files and **does not touch** accounts, rules, loans, loan movements or balances. A version above 2 is refused.
- **Restoring**: the whole file is parsed and every row built through the domain before anything is written; then every file to replace is read (REL-4: an unreadable file stops the restore); then the stored files of the seven fact files that exist are copied byte for byte to `data/backups/pre-restore-<yyyyMMdd-HHmmss>/` (`-2`, `-3`… on a clash; the app never deletes or overwrites anything there); only then each repository replaces its file atomically (REL-5). Several files are still not one atomic operation (see `docs/BACKLOG.md`): the pre-restore copy is what covers that.
- No cross-checks between sections (a movement whose loan is missing, a checkpoint whose account is missing): a backup of real data must always be restorable as it was.
- **The app never deletes** the original or a `.corrupte-*` copy: the user handles them by hand. To recover, replace the damaged file with a good one (its own name, e.g. `options.json.enc`) or move it away to start empty.

---

## Schema evolution

**Additive changes (preferred, no migration needed):** new optional properties, new enum members,
new entities/files. Verified by the compatibility tests below.

**No JSON version envelope for now.** Files are encrypted, whole-document rewrites; a
`"version": 1` field adds risk to every write path without payoff. Introduce **explicit
versioning only when a breaking shape change is unavoidable**, and then:

**Breaking change recipe (rare):**

```text
old shape --on load--> detect old shape --> project to new shape --> domain --> save (new shape)
```

- Migration is **lazy and write-through**: the old file is only rewritten once it validates and round-trips.
- Ship the old-shape sample + a test that proves `old JSON → load → save → load again` preserves semantics.
- Never "migrate and trash": keep a backup copy (the full backup of Settings → Backup, or the user's own copy) before the first write of the new shape.

---

## Golden datasets & compatibility tests

**Inputs:** synthetic/sanitized samples — **never personal encrypted data in the repo**.
One sample per repository, covering real cases:

- plain transactions, FX legs, dividends + withholding tax
- corporate actions (imported as Buy/Sell, per the IBKR importer)
- split / reverse-split rows (post #192: `Quantity` changed, `Amount` preserved)
- options, loans + movements, multi-currency, fractional quantities (funds)
- optional fields present/absent, older enum values (e.g. pre-extension fiat list), truncated-file repair cases

**Test shape (per repository):**

```text
legacy JSON  →  load  →  domain  →  save  →  load again  →  same semantic data
```

**Where:** `tests/MyAccountingApp.Core.Tests/Golden/` — one folder of samples per file of the storage
inventory (`transactions/`, `portfolio/`, `options/`, `accounts/`, `balances/`, `loans/`, `loan-movements/`, `conversions/`,
`pending_conversions/`, `api_quota/`, `market_quotes/`) and one `*GoldenTests.cs` class per folder.
Every round trip runs twice, in plain text and through `EncryptedJsonFileStorage` with a throwaway
test vault. `ImplicitHealingGoldenTests.cs` pins the behaviour for duplicates and unreadable files.
A test marked `Skip = "BUG: ..."` is a known incompatibility listed in `docs/BACKLOG.md`.

The backup envelope has its own golden files in `tests/MyAccountingApp.Application.Tests/Golden/full-export/` (`v2-complete.json`, pinned byte for byte against the export, and `v1-legacy.json`); the folder is not called `backup` because `.gitignore` ignores `Backup*/`.

**How to add a sample:**

1. Add `Golden/<folder>/<name>.json` with **fictitious** data only. `.gitignore` ignores `*.json`
   except under `tests/**/Golden/`; check with `git status` that the sample shows up.
2. For an older shape, name it `legacy-<what-is-missing>.json`, copy the shape from git history
   (`git log -p` on the entity and its repository) and note the commit in a comment on the test.
3. Add a `[Theory]` with `[InlineData(false)]` and `[InlineData(true)]` to the folder's test class,
   asserting concrete values (amounts, dates, quantities, currencies, enums), not just counts.
4. When a change alters a persisted shape, keep the previous sample as a legacy one; never edit an
   existing sample to make a test pass.

**Rule:** every persistence refactor ships these tests (Constitution rule 5).

---

## Recipe: moving a repository (Core → Infrastructure, when there is a driver)

One repository per MR, refactor-only:

1. Move the class, change the namespace.
2. Update DI registration.
3. Compatibility tests green.
4. Full suite green (Debug **and** Release with `-warnaserror --no-incremental`).
5. Verify the live JSON still loads (read-only check; never write on a refactor).
6. Delete the old class **last**.

The MR must contain no behavior change.

---

## What we are NOT doing

- No single "big bang" migration of all data into a new format.
- No file renames/reformats (breaks the user's backups and tooling).
- No SQLite until JSON stops being enough (see VISION/ARCHITECTURE).
- No AI inside deterministic financial paths.
- No unapproved data modification: **every change to real data needs explicit user OK**
  (imports/resets/one-off scripts included).

---

## Sequencing

1. **Live-data QA first** (blocking any persistence refactor): CEQ consolidation, dedup re-import, GBP normalization validated on the running app.
2. IBKR multi-year import (#23).
3. Then incremental architecture work: `Contracts` project, golden datasets, and — only with a driver — the `Core` → `Infrastructure` split.