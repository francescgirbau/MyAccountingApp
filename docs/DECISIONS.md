# Decisions de producte

Decisions vigents del product owner. Són d'obligat compliment, com la Constitució d'ARCHITECTURE.md.
Només el PO hi afegeix o en canvia entrades (via ticket). La més nova primer.

| Data | Decisió | Motiu |
|---|---|---|
| 2026-12-06 | Importar efectiu és idempotent: l'empremta d'una fila és (dia, import en valor absolut, moneda, descripció sense majúscules ni espais repetits), sense categoria; es compara amb les files del mateix compte (o del mateix `Source` si el fitxer no té compte) com a multiconjunt: per cada empremta, amb N files al fitxer i M ja desades, s'afegeixen max(0, N − M). La previsualització diu per fitxer quantes són noves i quantes ja existeixen; no hi ha cap opció per forçar-ho. | Reimportar no ha de duplicar; compres idèntiques legítimes no s'han de perdre. |
| 2026-12-06 | `TRANSFER` = surt del compte; `DEPOSIT` = entra al compte. El sentit el decideix el signe de l'import al fitxer original, mai les paraules de la descripció. | L'import es desa sense signe; les transferències rebudes es comptaven com a sortides. |
| 2026-12-06 | Primer es millora l'app amb les dades actuals; la recàrrega de zero a `data-v2/` amb contrast contra `data/` es fa al final (REF-1, aparcat). | Resultats visibles abans i una sola recàrrega amb l'app madura. |
| 2026-12-06 | Comptes actuals: ABN AMRO, Revolut individual, MyInvestor (compte i fons), SelfBank (compte i Sigma), Cobas, IBKR, Degiro, Trade Republic, Ledger (BTC), Yoroi (ADA), Coinbase, pis (50%), hipoteca (50%), préstec del pare. Caixa d'Enginyers es va tancar el 2023. | Llista confirmada per Francesc. |
| 2026-12-06 | El compte compartit de Revolut amb la Berta no forma part del patrimoni: l'enviament mensual des d'ABN AMRO és despesa de vida. | El compte es buida cada mes; el sobrant amortitza la hipoteca. |
| 2026-12-06 | Pis: valor WOZ; hipoteca: capital pendent del jaaroverzicht. Tots dos al 50% i actualitzats a mà a principi de cada any. | Fonts oficials, una actualització anual. |
| 2026-12-06 | Cada compte té saldo calculat (transaccions) i saldo real (columna de saldo del CSV o entrada manual); si no quadren, avís a Data Quality. | El patrimoni ha de ser fiable i dir quan no ho és. |
| 2026-12-06 | Les importacions es faran cada mes o trimestre; alguns valors, cada any. Cada compte mostra la data de les seves dades. | Freqüència prevista per Francesc. |
| 2026-12-05 | L'app existeix per mostrar el patrimoni de Francesc. Ordre: 1) fiabilitat (A5 + escriptures concurrents), 2) comptes, saldos i patrimoni actual, 3) evolució mensual des del 2021, 4) còpia de seguretat fora de l'ordinador, 5) importar l'històric 2015–2020. Per al patrimoni, el punt de partida són els saldos de cada compte a 2021-01-01. L'històric d'abans del 2021 (despeses, 2015–2020) es conserva i s'importarà més endavant; mai s'esborra cap transacció. | L'objectiu principal no està cobert: l'app no té comptes ni saldos. Abans del 2021 no hi havia inversions, però l'històric s'ha de preservar. |
| 2026-12-05 | Una sessió de Code = un ticket = una branca = un PR. Bugs fora d'abast van a `docs/BACKLOG.md`. | Evitar cadenes de canvis no revisats. |
| 2026-12-05 | Claude Code s'executa a Windows (pestanya Code de l'app, shell Git Bash). Sense WSL. | Un sol entorn. |
| 2026-12-05 | El vault no es desactiva ni es "pausa" durant el desenvolupament. | Les còpies en clar van crear dues fonts de dades divergents. |
| 2026-12-05 | Ruta de dades única: `Storage:DataDirectory` → `<repo>/data` en dev, `/app/data` a Docker (#232). | Abans la carpeta depenia del directori d'arrencada. |
| 2026-12-05 | Development treballa sempre amb dades reals, amb el vault actiu. Una sola font de veritat: `data/*.enc`. | Dades reals sense duplicar-les en clar. |
