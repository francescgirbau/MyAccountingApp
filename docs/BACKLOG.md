# MyAccountingApp — Backlog

Bugs i millores detectats fora d'abast; el PO decideix quan es fan.

## Importar efectiu no és idempotent — resolta (IMP-1)

- **Què era**: `ImportService` només deduplicava lots d'actius i potes FX; les transaccions d'efectiu s'afegien a cada importació, i reimportar un fitxer inflava el saldo calculat.
- **Com s'ha resolt**: l'import (carpeta i pujada, també la previsualització) casa per **multiconjunt** d'empremtes (dia, import en valor absolut, moneda, descripció normalitzada) dins del mateix compte (o del mateix `Source` si el fitxer no té compte) i afegeix només max(0, N − M) files per empremta. La previsualització diu, per fitxer, quantes files són noves i quantes ja existeixen. Vegeu `DECISIONS.md`.
- **Límit conegut**: una fila editada a mà (descripció o import canviats) ja no casa amb la del fitxer i tornaria a entrar en reimportar; per això Data Quality té `DUPLICATE_FINGERPRINT`. Tampoc es toquen mai les files ja existents: reimportar no corregeix les dades antigues (vegeu l'entrada de transferències).

## `POST /api/import/raw-csv` no és idempotent

- **Què**: la importació de CSV en cru (`Date,Description,Amount,Type`) afegeix totes les files cada vegada; no passa per `ImportService` i no té `Source`, així que no hi ha compte ni fitxer amb què comparar. Detectat a IMP-1 (que només cobreix carpeta i pujada).
- **On**: `ImportEndpoints.HandleRawCsvAsync` (Api).
- **Com reproduir-lo**: pujar dues vegades el mateix CSV a «Raw CSV» des d'Import.
- **Com s'hauria de fer**: el PO decideix si el raw CSV passa a tenir `Source` (nom del fitxer) i reutilitza `CashImportLedger`, o si es retira.
- **Gravetat**: baixa (importació manual poc usada).

## Transferències ja importades amb el sentit equivocat (fins a la recàrrega final)

- **Què**: fins a PAT-2B, els importadors d'ABN AMRO, MyInvestor, SelfBank i Degiro (i el CSV genèric) decidien `TRANSFER`/`DEPOSIT` per les paraules de la descripció i no pel signe de l'import. Una transferència **rebuda** quedava desada com `TRANSFER` (sortida) i `CashMovement` (PAT-2) la resta: el saldo calculat no quadra amb el real (`BALANCE_MISMATCH`) pel doble de l'import. PAT-2B arregla els importadors (regla: `TRANSFER` surt, `DEPOSIT` entra, el signe del fitxer original decideix; vegeu `DECISIONS.md`), però **no toca les dades ja importades** (Constitució 10).
- **On**: dades existents a `data/*.enc`; el codi ja és correcte (`BankCsvImportService.TransferCategory`).
- **Com reproduir-lo**: comparar el panell de saldos d'ABN AMRO (o SelfBank, MyInvestor, Degiro) amb el real; la diferència és el doble de l'import de les transferències rebudes.
- **Com s'hauria de fer**: es corregeix amb la recàrrega final de zero a `data-v2/` amb contrast contra `data/` (REF-1, aparcat; vegeu `DECISIONS.md`). Fins llavors, no reimportar fitxers per «arreglar-ho»: les files ja existents casen amb les del fitxer i no es corregeixen (IMP-1), i les que difereixen (descripció editada) entrarien com a duplicades.
- **Gravetat**: mitjana. Fins a la recàrrega, els avisos `BALANCE_MISMATCH` d'ABN AMRO (i de SelfBank, MyInvestor i Degiro) poden venir d'aquest defecte i no ser un error de dades. Revolut no n'és afectat: el seu importador no emet mai `TRANSFER` (vegeu l'entrada següent), així que un `BALANCE_MISMATCH` de Revolut no ve d'aquí.

## Les files `TRANSFER` de Revolut es desen com a ingrés o despesa, no com a moviment entre comptes

- **Què**: `RevolutImportService.Classify` converteix les files de tipus `TRANSFER` en `INCOME` (import positiu o «FROM CUENTA FLEXIBLE») o `EXPENSE` (negatiu) i mai en `TRANSFER`/`DEPOSIT`. El saldo quadra (el signe es conserva), però una transferència entre comptes propis comptaria com a ingrés o despesa als resums anuals. El fitxer no distingeix transferències a comptes propis de pagaments a tercers.
- **On**: `RevolutImportService.Classify` (Core).
- **Com reproduir-lo**: importar un extracte de Revolut amb una fila `TRANSFER` cap a un compte propi i mirar-la a Transactions.
- **Com s'hauria de fer**: el PO ha de decidir quines files `TRANSFER` de Revolut són entre comptes propis (p. ex. per descripció) i aplicar-hi la regla de signe de `DECISIONS.md`.
- **Gravetat**: mitjana (distorsiona despeses/ingressos, no els saldos).

## Moviments que els importadors no desen fan que el saldo no quadri

- **Què**: el saldo calculat només suma el que s'ha desat. No hi entren: les files de Revolut amb tipus diferent de `DEPOSIT`, `CARD PAYMENT`, `CARD REFUND`, `ATM` i `TRANSFER` (p. ex. canvis de divisa o `EXCHANGE`), les de `BALANCE MIGRATION`, les que no estan `COMPLETED`, les d'ABN amb import 0, i les transaccions creades a mà (sense `Source`, vegeu més amunt). Cadascuna fa aparèixer un `BALANCE_MISMATCH` que no és un error de dades.
- **On**: `RevolutImportService.Classify`, `AbnAmroImportService`; `BalanceService` (Application).
- **Com reproduir-lo**: importar un extracte de Revolut amb un canvi de divisa i comparar el saldo real amb el calculat.
- **Gravetat**: mitjana: el primer cop que Francesc miri Data Quality, esperi uns quants avisos i els revisi un a un.

## Els fitxers d'ABN AMRO anteriors al 2025 no porten saldo

- **Què**: `endsaldo` val `NaN` a ABN_2022–ABN_2024 (només ABN_2025 té saldos). PAT-2 ho llegeix correctament (no desa res d'aquestes files), però el compte d'ABN només tindrà checkpoints automàtics des del 2025. Per al punt de partida del patrimoni (2021-01-01, DECISIONS) caldrà un checkpoint manual.
- **On**: `BalanceCsvReader` (Core).
- **Gravetat**: informativa.

## La còpia de seguretat no inclou comptes, regles, préstecs ni moviments de préstec

- **Què**: `GET /api/backup` només exporta transaccions, lots i opcions, i `POST /api/backup` només els restaura. `accounts.json` (comptes i regles, PAT-1), `balances.json` (checkpoints de saldo, PAT-2), `loans.json` i `loan-movements.json` queden fora: restaurar una còpia no els recupera, i no estan coberts per la còpia fora de l'ordinador que es planeja.
- **On**: `BackupEndpoints` (Api).
- **Com reproduir-lo**: crear un compte i una regla, descarregar la còpia i comprovar que no hi apareixen.
- **Gravetat**: mitjana (les regles es poden refer a mà, però triguen; els préstecs no es poden refer sense tornar-los a escriure).

## Les files sense `Source` no es poden assignar a cap compte

- **Què**: l'assignació a comptes (PAT-1) casa patrons sobre `Source`. Les transaccions creades a mà (sense fitxer d'origen) tenen `Source` nul i no apareixen a "Fonts sense compte" ni cap regla les cobreix: la columna Account queda buida. Els moviments de préstec mostren la font `Loan`, que sí es pot assignar amb una regla `Loan`.
- **On**: `AccountService.GetUnassignedSources` i `SourceRule.Matches` (Application, Domain).
- **Com reproduir-lo**: crear una transacció des de la pàgina Transactions i mirar la columna Account.
- **Gravetat**: baixa ara; el PO ha de decidir si les files manuals van a un compte (potser un camp `AccountId` explícit). PAT-2 no les compta a cap saldo calculat (no pertanyen a cap compte), i això pot fer que un saldo no quadri.

## Robustesa de la cua de pendents — resolta (REL-6)

- **Què era**: tres defectes de `pending_conversions.json` i del seu processament: items en `Processing` per sempre si el vault es bloquejava o l'API s'aturava a mitja passada; encuar i marcar estats alhora podia perdre, duplicar o revertir un item; una data amb els intents esgotats (`Failed`) no es tornava a demanar mai. Confirmat amb tests i corregit a REL-6.
- **Pendent**: quan es fusioni el PR de REL-6, les tres branques aparcades es poden esborrar del remot: `fix/cua-pendents-processing-orfes`, `fix/cua-pendents-escriptures-atomiques` i `fix/cua-pendents-failed-esgotats`.

## Escriptures concurrents als repositoris JSON — resolta (REL-5)

- **Què era**: peticions simultànies podien perdre escriptures, fallar llegint mentre es desava o deixar memòria i fitxer diferents. Confirmat amb tests i corregit a REL-5.
- **Pendent**: quan es fusioni el PR de REL-5, la branca aparcada `fix/concurrencia-repositoris-json` (commit `580a172`) es pot esborrar del remot.

## Les operacions amb diverses escriptures no són atòmiques en conjunt

- **Què**: des de REL-5 cada operació sobre un fitxer és atòmica, però les que en fan diverses no ho són com a conjunt: una petició simultània en pot veure la meitat, i si una escriptura falla les anteriors queden fetes. Afecta la creació d'un préstec amb el desemborsament, un reemborsament amb interès, l'esborrat d'un préstec (un reemborsament simultani pot quedar orfe), les dues potes d'un canvi de divisa, l'esborrat per any, la restauració d'una còpia, el reset i la importació (tres fitxers). Detectat llegint el codi, sense test.
- **On**: `LoanCommandService` i `ImportService` (Application); `TransactionsEndpoints`, `BackupEndpoints` i `ImportEndpoints` (Api).
- **Com reproduir-lo**: amb `InterleavingVaultService`, afegir un reemborsament mentre `DeleteLoan` esborra els moviments.
- **Gravetat**: baixa (cal que coincideixin dues accions o que falli una escriptura).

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

## Proposta: recuperar el `Source` dels lots que ja s'ha perdut

- **Què**: fins a REL-2, cada escriptura del portfolio després d'una recàrrega esborrava la procedència dels lots. REL-2 evita noves pèrdues però no recupera res.
- **On**: `portfolio.json` (dades), `ImportService` i els parsers de `Core/Imports`.
- **Com es podria fer** (sense provar amb dades reals):
  - `Transaction.Source` no sembla útil: `ImportService` només marca el lot, no la transacció que porta a dins, i els parsers de brokers no creen cap fila bessona a `transactions.json` per a un lot. Segons el codi, és buit.
  - Tornar a parsejar els CSV originals sense desar res i casar cada lot sense `Source` amb `AssetTransaction.GetFingerprint()` (símbol, data, quantitat, import, moneda, tipus i descripció); assignar el nom del fitxer només quan la coincidència és d'un sol fitxer. Els lots amb split aplicat, símbol editat o creats a mà no casarien. Requereix una migració revisada (Constitució 1, 2 i 10).
  - Còpies de `portfolio.json` o còpies de seguretat anteriors a la pèrdua podrien conservar el camp. No comprovat que n'hi hagi cap.
- **Gravetat**: mitjana (traçabilitat; imports i quantitats no es veuen afectats).

## Editar una pota FX no revalida la parella

- **Què**: des de REL-3, editar una pota d'un canvi de divisa en conserva `FxPairId`, `FxLeg` i `FxBrokerRate`, però no recalcula ni valida la parella. Canviant-ne l'import, la moneda o la data, la parella pot deixar de complir `ValidatePair` (taxa del broker, dies entre potes, monedes) sense cap avís: Data Quality només marca potes sense parella (`UnmatchedFxLegs`). A més, canviar la categoria d'una pota des del formulari es rebutja amb 400 ("Fx pair data is only allowed on FX_CONVERSION"); per treure-la de la parella només hi ha el canvi de categoria en bloc, que deixa l'altra pota òrfena.
- **On**: `MapPut` de `transactions` (`Api/Endpoints/TransactionsEndpoints.cs`), `FxConversionPairing` i `ValidationQuery` (Application).
- **Com reproduir-lo**: crear un canvi amb taxa a `POST /api/transactions/fx` i editar l'import d'una pota.
- **Gravetat**: baixa (cap import es perd; la parella pot quedar incoherent).

## Les edicions anteriors a REL-3 no es recuperen

- **Què**: fins a REL-3, cada edició d'una fila n'esborrava `Source` i `NeedsReview`; canviar la categoria d'una pota FX la desaparellava (conservant la categoria, l'edició es rebutjava amb 400); i editar una opció des del formulari en posava la categoria a `EXPENSE`. REL-3 evita noves pèrdues però no recupera res. No verificat quantes files de `data/` hi estan afectades.
- **On**: `transactions.json`, `portfolio.json` i `options.json` (dades).
- **Com reproduir-lo**: cercar opcions amb categoria `EXPENSE` i potes FX sense parella a Data Quality (les potes desaparellades pel canvi de categoria deixen l'altra òrfena).
- **Gravetat**: mitjana (traçabilitat i categories; imports i quantitats no es veuen afectats).

## No es poden editar els lots amb import zero

- **Què**: el domini admet import zero a les potes `INVESTMENT`/`DIVESTMENT` (tancaments d'opcions d'IBKR), però el validador exigeix import positiu i `PUT /api/asset-transactions/{id}` respon 400, encara que només es canviï el símbol. Detectat llegint el codi, sense test. No verificat si n'hi ha cap a `data/`.
- **On**: `TransactionValidator` (Application) i els `MapPut` de `transactions` i `asset-transactions`.
- **Com reproduir-lo**: desar un lot `INVESTMENT` amb import 0 i editar-ne la descripció.
- **Gravetat**: baixa.

## Editar un moviment de préstec en canvia l'identificador de la transacció

- **Què**: `UpdateMovement` crea una `Transaction` nova per al moviment: canvia el seu `Id` a cada edició i no conserva cap camp que el formulari no porti (avui només `Source`, que es torna a posar a `"Loan"`). Detectat llegint el codi, sense test.
- **On**: `LoanCommandService.UpdateMovement` (Application), `PATCH /api/loans/{loanId}/movements/{movementId}`.
- **Com reproduir-lo**: editar un moviment i comparar l'`Id` de la transacció abans i després.
- **Gravetat**: baixa.

## Activar el vault deixa una còpia en clar (`.bak`)

- **Què**: en migrar un fitxer en clar a `.enc`, se'n desa una còpia sense xifrar `<fitxer>.bak` que no s'esborra. No comprovat si n'hi ha cap a `data/`.
- **On**: `src/MyAccountingApp.Core/Persistence/EncryptedJsonFileStorage.cs` (`ReadText`).
- **Com reproduir-lo**: amb un directori temporal, desar un JSON en clar i llegir-lo amb un vault desbloquejat.
- **Gravetat**: mitjana (dades financeres en clar al disc).

## Formes antigues que ja no es carreguen

- **Què**: tres formes que l'historial de git permetia escriure i que ara perden files. No verificat si n'hi ha cap a `data/`.
  - `options.json` pla de `ca37181` (amb `Premium`, sense `Transaction`): no es carrega. Des de REL-4 el fitxer es dona per il·legible (503) i no es sobreescriu.
  - `portfolio.json` amb un lot `"Type": "Dividend"` (de `cbf9081` a `39100c9`): no es carrega cap lot, tampoc els bons. Des de REL-4, 503 i el fitxer no es toca.
  - `transactions.json` amb `Id` tot a zeros (`a262929`): la deduplicació per `Id` deixa només l'última fila i reescriu el fitxer.
- **On**: `JsonOptionTransactionRepository`, `JsonPortfolioRepository` i `JsonTransactionRepository` (Core).
- **Com reproduir-lo**: treure el `Skip` de `OptionsGoldenTests.Legacy_FlatShape_Loads`, `PortfolioGoldenTests.Legacy_DividendType_DoesNotLoseOtherLots` i `TransactionsGoldenTests.Legacy_EmptyIds_KeepEveryRow`.
- **Gravetat**: baixa (formes de l'època de prototip) si `data/` no en conté; alta si en conté.

## `Initialize(GetAll())` sense còpia buidaria transaccions i portfolio

- **Què**: `InMemoryTransactionRepository` i `InMemoryPortfolioRepository` retornen la llista interna, i `Initialize` la buida abans de copiar-hi l'argument. Des de REL-4 els `Composite*` en fan una còpia abans (amb test a transaccions); cridant directament un `InMemory*` amb el seu propi `GetAll()` encara es buida. Cap crida actual d'Api ni d'Application ho fa.
- **On**: `InMemoryTransactionRepository`, `InMemoryPortfolioRepository` i els `Composite*` corresponents (Core).
- **Com reproduir-lo**: `repo.Initialize(repo.GetAll())` sobre un `InMemoryTransactionRepository` amb files.
- **Gravetat**: baixa (latent; els fitxers ja no hi estan exposats).

## La Web no mostra quin fitxer és il·legible

- **Què**: des de REL-4 l'API respon 503 amb el nom del fitxer, però les pàgines que carreguen amb `GetFromJsonAsync` o `EnsureSuccessStatusCode` descarten el cos i mostren, com a molt, un error genèric. Detectat llegint el codi, sense provar-ho a la UI.
- **On**: pàgines de `MyAccountingApp.Web`.
- **Com reproduir-lo**: amb un directori de dades de prova, deixar `options.json` truncat i obrir la pàgina d'opcions.
- **Gravetat**: baixa (cap dada es perd; el missatge es veu a la resposta de l'API i al log).

## Sense vault inicialitzat, els fitxers `.enc` es tracten com si no existissin

- **Què**: si falta `vault.meta` (o el vault està desactivat) però hi ha fitxers `.enc`, cada repositori mira només el fitxer en clar, el dona per inexistent i carrega buit; una alta hi crearia un JSON en clar. Els `.enc` no es sobreescriuen. Detectat llegint el codi, sense test.
- **On**: `EncryptedJsonFileStorage` i `DataFile` (Core).
- **Com reproduir-lo**: amb un directori temporal, desar dades amb vault, esborrar-ne `vault.meta` i arrencar.
- **Gravetat**: mitjana (l'app sembla buida i es poden crear dades en clar).

## Un `conversions.json` il·legible gasta els intents de la cua de pendents

- **Què**: si el fitxer de conversions no es pot llegir, el processador de la cua demana igualment les taxes al proveïdor (gasta quota), falla en desar-les i marca els items com a fallats fins a esgotar els intents (vegeu "Robustesa de la cua de pendents", resolta a REL-6). Detectat llegint el codi, sense test.
- **On**: `CurrencyRatePendingWorkProcessor` i `PendingWorkDispatcher` (Application).
- **Com reproduir-lo**: processar la cua amb un repositori de conversions que llanci `DataFileUnreadableException`.
- **Gravetat**: baixa.

## Un 429 de CoinGecko descarta també les taxes fiat del dia

- **Què**: `CompositeCurrencyConverter.FetchAllRatesAsync` demana primer les taxes fiat i després BTC; si CoinGecko respon 429, l'excepció es porta tot el resultat encara que Frankfurter hagi respost 200. El dia queda pendent, es fa servir una taxa anterior i el log en culpa el proveïdor equivocat ("quota exhausted for frankfurter"). Vist a l'API real obrint Portfolio (REL-4, codi anterior al ticket): desenes de dies seguits, alguns amb taxes de 5 dies abans.
- **On**: `CompositeCurrencyConverter` i `CoinGeckoCurrencyConverter` (Core), `CurrencyRateService.GetConversionAsync` (Application).
- **Com reproduir-lo**: amb fakes, un proveïdor fiat que respon i un de BTC que llanci `CurrencyApiQuotaExceededException`; `FetchAllRatesAsync` no retorna cap taxa.
- **Gravetat**: mitjana (conversions a EUR amb taxes antigues o no disponibles, i càrrega lenta: `/api/portfolio/return` va trigar 7 s).

## Els dies de conversions ja desats abans de PAT-4 no tenen la taxa d'ADA

- **Què**: la cache de conversions desa un registre per dia amb totes les taxes. Els dies desats abans d'afegir ADA no en porten, i `GetConversionAsync` serveix el dia desat sense tornar-lo a demanar: un compte `Crypto` en ADA valorat un dia desat abans de PAT-4 (avui inclòs, si ja era a la cache) mostra `NoFxRate` (sense valor en EUR) fins que es torna a sincronitzar aquell tram.
- **On**: `CurrencyRateService.GetConversionAsync` (Application); `POST /api/conversions/sync` ho arregla per rangs.
- **Com reproduir-lo**: crear un compte `Crypto` amb moneda `ADA`, entrar-hi una quantitat i valorar-lo un dia que ja era a la cache abans de PAT-4: «No exchange rate».
- **Com s'hauria de fer**: ara, `POST /api/conversions/sync` amb `from`/`to` que cobreixin els dies que es vulguin valorar (cal quota/xarxa; CoinGecko gratuït limita l'històric). Ticket propi si es vol automàtic: tornar a demanar un dia quan li falta una cripto configurada.
- **Gravetat**: baixa (és una passada manual, una sola vegada).

## Un error de CoinGecko en una moneda fa fallar tota la sincronització del tram

- **Què**: `CompositeCurrencyConverter` demana les cripto una darrere l'altra i qualsevol excepció (p. ex. un 429 d'ADA) s'ha propagat: el tram sencer, fiat inclosa, no es desa. Abans només hi havia BTC; amb ADA hi ha el doble de peticions a CoinGecko per sincronització i el risc és més gran.
- **On**: `CompositeCurrencyConverter.FetchAllRatesAsync` / `FetchRangeAsync` (Core).
- **Com reproduir-lo**: provar-ho amb un proveïdor cripto que llenci en la segona moneda: el resultat fiat es perd.
- **Com s'hauria de fer**: ticket propi: aïllar l'error de cada proveïdor dedicat (registrar-lo i seguir amb la resta) o decidir explícitament que el tram falla sencer.
- **Gravetat**: mitjana si CoinGecko limita amb freqüència; informativa en cas contrari.

## `ValueEur` i `OwnShareEur` poden diferir d'un cèntim

- **Què**: `ToEurConverter` arrodoneix a 2 decimals cada conversió i `OwnShareEur` es converteix a part de `ValueEur` (no és `ValueEur × %`). Amb un 50 % i un import imparell les dues xifres poden no quadrar al cèntim.
- **On**: `AccountValuationService.ToEurAsync`, `ToEurConverter.ToEurAsync`.
- **Gravetat**: informativa; PAT-5 (suma de patrimoni) ha de decidir si suma `OwnShareEur` (recomanat, és el que s'ha convertit sense error acumulat).

## La línia d'Inversions barreja dues regles de taxa de canvi (PAT-5)

- **Què**: el valor de mercat de la línia d'Inversions del patrimoni ve de `PortfolioOverviewQuery`, que converteix amb l'última taxa en o abans del dia **sense límit de dies** (`ConversionRepository.GetLatestOnOrBefore`); el cost de les posicions sense preu (valorades al cost) es converteix amb `IToEurConverter` (taxa exacta o ≤ 5 dies, `ConversionNotAvailableException` més enllà). Amb taxes velles dues posicions en la mateixa moneda es poden valorar amb taxes diferents.
- **On**: `PortfolioOverviewQuery.ToEur` i `AccountValuationService.PositionsAsync` (des de PAT-6A; abans, `NetWorthQuery.InvestmentsAsync`).
- **Com reproduir-lo**: una posició en USD amb preu i una altra sense preu, amb l'última taxa USD de fa més de 5 dies: la primera es converteix, la segona surt «sense valor».
- **Gravetat**: baixa; PAT-6A ha substituït la línia provisional per comptes però manté les dues regles (reaprofita l'overview), de manera que el problema continua per compte.

## Una venda de lots en un compte no cobreix compres d'un altre (traspàs de títols) (PAT-6A)

- **Què**: des de PAT-6A les posicions es calculen per compte (FIFO sobre els lots de les seves fonts), no globalment. Un traspàs de títols entre comptes que consti com una venda en un `Source` i una compra en un altre deixa el primer compte amb quantitat negativa (que l'overview exclou: només compta posicions llargues) i el segon amb la compra: el total de la classe Inversions pot ser més gran que el que donava l'overview global (que compensava la venda amb la compra).
- **On**: `PortfolioOverviewQuery.GetOverviewAsync` amb filtre (`NetWorthQuery` / `AccountValuationService.PositionsAsync`).
- **Com reproduir-lo**: un lot `Buy` de 10 AAA a `broker1.csv`, un `Sell` de 10 AAA a `broker1.csv` com a traspàs de sortida i un `Buy` de 10 AAA a `broker2.csv` com a traspàs d'entrada: el compte 2 val 10 AAA i el compte 1 no val res (correcte); però si només consta la sortida a `broker1.csv` sense la compra original, el compte 1 queda amb -10 i desapareix, i el compte 2 val 10 AAA mentre globalment seria 0.
- **Com s'hauria de fer**: ticket propi si les dades reals ho mostren (no s'ha pogut comprovar sense dades): detectar-ho a Data Quality (`FIFO_SHORTFALL` per compte) abans de decidir un tractament.
- **Gravetat**: baixa; depèn de les dades reals.

## Una opció caducada que no s'ha tancat consta com a oberta (PAT-6A)

- **Què**: el detall dels comptes `Funds`/`Brokerage` compta com a «obertes» les opcions amb quantitat neta diferent de zero, i les opcions que ja han expirat sense una pota de tancament (p. ex. les 7 potes IBKR 2026 pendents als pendents operatius) hi surten igualment.
- **On**: `AccountValuationService.OpenOptionCount`.
- **Gravetat**: informativa (les opcions no es valoren; només és el recompte de l'avís).

## L'efectiu dels brokers no es reconcilia amb les transaccions (PAT-6B)

- **Què**: els comptes `Brokerage` només tenen saldo real (checkpoints de Degiro, IBKR o manuals); no tenen saldo calculat ni avís `BALANCE_MISMATCH`, perquè els moviments d'efectiu d'un broker (compres, vendes, FX, dividends, comissions) no estan tots al llibre de `Transaction`.
- **On**: `BalanceService.GetAccountBalance` / `GetMismatchWarnings` (només `Cash`).
- **Gravetat**: informativa; decisió de producte (PO) si es vol reconciliar i amb quin conjunt de moviments.

## `ToEurConverter` arrodoneix cada conversió a 2 decimals (PAT-6B)

- **Què**: `ToEurConverter.ToEurAsync` fa `Math.Round(amount / rate, 2)` en cada conversió; l'efectiu per moneda i la part pròpia (`ownShare`) es converteixen per separat i després se sumen, de manera que la suma d'arrodoniments pot diferir en cèntims de convertir el total. Contradiu «cap arrodoniment en càlculs intermedis» de CLAUDE.md.
- **On**: `src/MyAccountingApp.Application/Services/ToEurConverter.cs`, usat per `AccountValuationService`.
- **Gravetat**: baixa (cèntims).

