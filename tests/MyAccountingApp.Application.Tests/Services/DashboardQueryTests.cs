using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public class DashboardQueryTests
{
    private static readonly DateOnly AsOf = new(2026, 8, 11);

    [Fact]
    public async Task GetAsync_ShouldComputeCashYtdAndMtd()
    {
        FakeTxRepo txRepo = new();
        txRepo.Add(new Transaction(new DateTime(2026, 1, 10), "Salary", new Money(1000, "EUR"), TransactionCategory.INCOME));
        txRepo.Add(new Transaction(new DateTime(2026, 1, 15), "Rent", new Money(400, "EUR"), TransactionCategory.EXPENSE));
        txRepo.Add(new Transaction(new DateTime(2026, 1, 20), "Transfer", new Money(200, "EUR"), TransactionCategory.TRANSFER));
        txRepo.Add(new Transaction(new DateTime(2026, 8, 1), "Bonus", new Money(500, "EUR"), TransactionCategory.INCOME));
        txRepo.Add(new Transaction(new DateTime(2026, 8, 5), "Groceries", new Money(100, "EUR"), TransactionCategory.EXPENSE));
        txRepo.Add(new Transaction(new DateTime(2025, 12, 30), "Old", new Money(999, "EUR"), TransactionCategory.INCOME));
        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(1500, dashboard.Cash.OperatingYtd.Income);
        Assert.Equal(500, dashboard.Cash.OperatingYtd.Expenses);
        Assert.Equal(1000, dashboard.Cash.OperatingYtd.NetOperatingCashFlow);
        Assert.Equal(200, dashboard.Cash.InternalYtd.Transfers);
        Assert.Equal(0, dashboard.Cash.InternalYtd.Deposits);
        Assert.Equal(500, dashboard.Cash.OperatingMtd.Income);
        Assert.Equal(100, dashboard.Cash.OperatingMtd.Expenses);
        Assert.Equal(400, dashboard.Cash.OperatingMtd.NetOperatingCashFlow);
    }

    [Fact]
    public async Task GetAsync_ShouldComputeFifoPortfolioTotals()
    {
        FakePfRepo pfRepo = new();
        pfRepo.Add(CreateAsset("AAPL", new DateTime(2026, 1, 5), 10, 1000, AssetTransactionType.Buy));
        pfRepo.Add(CreateAsset("AAPL", new DateTime(2026, 8, 3), 2, 300, AssetTransactionType.Sell));
        DashboardQuery query = new(new FakeTxRepo(), pfRepo, new FakeOptionRepo(), new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(800, dashboard.Portfolio.TotalCostBasisEur);
        Assert.Equal(100, dashboard.Portfolio.RealizedGainLossYtdEur);
        Assert.Equal(1, dashboard.Portfolio.OpenPositionCount);
        Assert.Equal(1, dashboard.Portfolio.SymbolCount);
        Assert.Null(dashboard.Portfolio.TotalMarketValueEur);
        Assert.Equal(1000, dashboard.Cash.InvestingYtd.Purchases);
        Assert.Equal(300, dashboard.Cash.InvestingYtd.Sales);
        Assert.Equal(-700, dashboard.Cash.InvestingYtd.NetInvestedCash);
    }

    [Fact]
    public async Task GetAsync_ShouldOnlyCountInvestingWithinYtd()
    {
        FakePfRepo pfRepo = new();
        pfRepo.Add(CreateAsset("MSFT", new DateTime(2025, 11, 10), 5, 500, AssetTransactionType.Buy));
        pfRepo.Add(CreateAsset("MSFT", new DateTime(2026, 3, 2), 3, 350, AssetTransactionType.Buy));
        pfRepo.Add(CreateAsset("MSFT", new DateTime(2026, 7, 15), 1, 120, AssetTransactionType.Sell));
        DashboardQuery query = new(new FakeTxRepo(), pfRepo, new FakeOptionRepo(), new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(350, dashboard.Cash.InvestingYtd.Purchases);
        Assert.Equal(120, dashboard.Cash.InvestingYtd.Sales);
        Assert.Equal(-230, dashboard.Cash.InvestingYtd.NetInvestedCash);
    }

    [Fact]
    public async Task GetAsync_ShouldAlert_WhenNonEurMovementsExist()
    {
        FakeTxRepo txRepo = new();
        txRepo.Add(new Transaction(new DateTime(2026, 1, 10), "USD income", new Money(100, "USD"), TransactionCategory.INCOME));
        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        DashboardAlertDto alert = Assert.Single(dashboard.Alerts);
        Assert.Equal("UNCONVERTED_CURRENCY", alert.Code);
        Assert.Equal("/conversions", alert.Link);
    }

    [Fact]
    public async Task GetAsync_ExcludesFxLegsFromTransfersAndDeposits()
    {
        Guid pairId = Guid.NewGuid();
        FakeTxRepo txRepo = new();
        txRepo.Add(CreateFxLeg(new DateTime(2026, 2, 1), "FX out", 490.24m, "EUR", pairId, FxLeg.Out));
        txRepo.Add(CreateFxLeg(new DateTime(2026, 2, 1), "FX in", 545.20m, "USD", pairId, FxLeg.In));
        txRepo.Add(new Transaction(new DateTime(2026, 2, 2), "Transfer", new Money(200, "EUR"), TransactionCategory.TRANSFER));
        txRepo.Add(new Transaction(new DateTime(2026, 2, 2), "Deposit", new Money(200, "EUR"), TransactionCategory.DEPOSIT));
        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(200, dashboard.Cash.InternalYtd.Transfers);
        Assert.Equal(200, dashboard.Cash.InternalYtd.Deposits);
        Assert.Equal(490.24m, dashboard.Cash.InternalYtd.FxOut);
        Assert.Equal(0, dashboard.Cash.InternalYtd.FxIn);
        Assert.Equal(-490.24m, dashboard.Cash.InternalYtd.FxNet);
    }

    [Fact]
    public async Task GetAsync_ShouldIncludeOptionPremsInInvestingYtd()
    {
        FakePfRepo pfRepo = new();
        pfRepo.Add(CreateAsset("AAPL", new DateTime(2026, 1, 5), 10, 1000, AssetTransactionType.Buy));
        FakeOptionRepo optRepo = new();
        optRepo.Add(CreateOption("SPX", new DateTime(2026, 3, 10), 50, AssetTransactionType.Buy));
        optRepo.Add(CreateOption("SPX", new DateTime(2026, 4, 12), 30, AssetTransactionType.Sell));
        DashboardQuery query = new(new FakeTxRepo(), pfRepo, optRepo, new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(1050, dashboard.Cash.InvestingYtd.Purchases);
        Assert.Equal(30, dashboard.Cash.InvestingYtd.Sales);
        Assert.Equal(-1020, dashboard.Cash.InvestingYtd.NetInvestedCash);
    }

    [Fact]
    public async Task GetAsync_ShouldExcludeOptionPremsOutsideYtd()
    {
        FakeOptionRepo optRepo = new();
        optRepo.Add(CreateOption("SPX", new DateTime(2025, 11, 20), 200, AssetTransactionType.Buy));
        optRepo.Add(CreateOption("SPX", new DateTime(2026, 2, 5), 40, AssetTransactionType.Buy));
        DashboardQuery query = new(new FakeTxRepo(), new FakePfRepo(), optRepo, new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(40, dashboard.Cash.InvestingYtd.Purchases);
        Assert.Equal(0, dashboard.Cash.InvestingYtd.Sales);
        Assert.Equal(-40, dashboard.Cash.InvestingYtd.NetInvestedCash);
    }

    [Fact]
    public async Task GetAsync_ShouldIncludeOptionPremsWithNoAssets()
    {
        FakeOptionRepo optRepo = new();
        optRepo.Add(CreateOption("SPX", new DateTime(2026, 6, 1), 120, AssetTransactionType.Sell));
        DashboardQuery query = new(new FakeTxRepo(), new FakePfRepo(), optRepo, new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(0, dashboard.Cash.InvestingYtd.Purchases);
        Assert.Equal(120, dashboard.Cash.InvestingYtd.Sales);
        Assert.Equal(120, dashboard.Cash.InvestingYtd.NetInvestedCash);
    }

    [Fact]
    public async Task GetAsync_ShouldAlert_WhenOptionPremsInNonEur()
    {
        FakeOptionRepo optRepo = new();
        Transaction optionTx = new Transaction(new DateTime(2026, 5, 10), "OPT USD", new Money(80, "USD"), TransactionCategory.DIVESTMENT);
        optRepo.Add(new OptionTransaction(optionTx, "SPX", "ISIN", 1, AssetTransactionType.Sell));
        DashboardQuery query = new(new FakeTxRepo(), new FakePfRepo(), optRepo, new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        DashboardAlertDto alert = Assert.Single(dashboard.Alerts);
        Assert.Equal("UNCONVERTED_CURRENCY", alert.Code);
    }

    [Fact]
    public async Task GetAsync_ShouldIncludeOptionCostBasisInPortfolioSnapshot()
    {
        FakePfRepo pfRepo = new();
        pfRepo.Add(CreateAsset("AAPL", new DateTime(2026, 1, 5), 10, 1000, AssetTransactionType.Buy));
        FakeOptionRepo optRepo = new();

        // Open long option: buy 50 premium, no close -> cost basis 50.
        optRepo.Add(CreateOption("SPX", new DateTime(2026, 3, 10), 50, AssetTransactionType.Buy));
        DashboardQuery query = new(new FakeTxRepo(), pfRepo, optRepo, new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(1050, dashboard.Portfolio.TotalCostBasisEur);
        Assert.Equal(0, dashboard.Portfolio.RealizedGainLossYtdEur);
        Assert.Equal(2, dashboard.Portfolio.OpenPositionCount);
        Assert.Equal(2, dashboard.Portfolio.SymbolCount);
    }

    [Fact]
    public async Task GetAsync_ShouldCountShortOptionAsOpenPosition()
    {
        FakeOptionRepo optRepo = new();
        optRepo.Add(CreateOption("SPX", new DateTime(2026, 3, 10), 100, AssetTransactionType.Sell));
        DashboardQuery query = new(new FakeTxRepo(), new FakePfRepo(), optRepo, new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(-100, dashboard.Portfolio.TotalCostBasisEur);
        Assert.Equal(1, dashboard.Portfolio.OpenPositionCount);
        Assert.Equal(1, dashboard.Portfolio.SymbolCount);
        Assert.Equal(0, dashboard.Portfolio.RealizedGainLossYtdEur);
    }

    [Fact]
    public async Task GetAsync_ShouldIncludeOptionRealizedPnlYtd()
    {
        FakeOptionRepo optRepo = new();
        optRepo.Add(CreateOption("SPX", new DateTime(2026, 3, 10), 100, AssetTransactionType.Sell));
        optRepo.Add(CreateOption("SPX", new DateTime(2026, 4, 12), 70, AssetTransactionType.Buy));
        DashboardQuery query = new(new FakeTxRepo(), new FakePfRepo(), optRepo, new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(0, dashboard.Portfolio.TotalCostBasisEur);
        Assert.Equal(30, dashboard.Portfolio.RealizedGainLossYtdEur);
        Assert.Equal(0, dashboard.Portfolio.OpenPositionCount);
        Assert.Equal(1, dashboard.Portfolio.SymbolCount);
    }

    [Fact]
    public async Task GetAsync_Loans_FlowIntoInternalYtdLoanBuckets_ButNotOperatingOrInvesting()
    {
        FakeTxRepo txRepo = new();
        txRepo.Add(new Transaction(new DateTime(2026, 1, 10), "Salary", new Money(1000, "EUR"), TransactionCategory.INCOME));
        FakeLoanRepository loanRepo = new();
        FakeLoanMovementRepository movementRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(new Loan(loanId, "Berta", LoanDirection.Borrowed, new Money(5000, "EUR"), new DateTime(2026, 3, 1)));
        movementRepo.Add(CreateLoanMovement(loanId, 5000, new DateTime(2026, 3, 1), LoanMovementType.Disbursement, TransactionCategory.LOAN_IN));
        movementRepo.Add(CreateLoanMovement(loanId, 500, new DateTime(2026, 6, 1), LoanMovementType.Repayment, TransactionCategory.LOAN_OUT));
        LoanQuery loanQuery = new(loanRepo, movementRepo);
        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery(), loanQuery, movementRepo);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Equal(1000, dashboard.Cash.OperatingYtd.Income);
        Assert.Equal(0, dashboard.Cash.InvestingYtd.NetInvestedCash);

        // Loan movements are real cash in/out but live in their own buckets, not Deposits/Transfers.
        Assert.Equal(0, dashboard.Cash.InternalYtd.Deposits);
        Assert.Equal(0, dashboard.Cash.InternalYtd.Transfers);
        Assert.Equal(5000, dashboard.Cash.InternalYtd.LoanIn);
        Assert.Equal(500, dashboard.Cash.InternalYtd.LoanOut);
        Assert.Equal(4500, dashboard.Cash.InternalYtd.LoanNet);
        Assert.NotNull(dashboard.Cash.LoansYtd);
        Assert.Equal(5000, dashboard.Cash.LoansYtd.Disbursed);
        Assert.Equal(500, dashboard.Cash.LoansYtd.Repaid);
        Assert.Equal(4500, dashboard.Cash.LoansYtd.NetOutstanding);
    }

    [Fact]
    public async Task GetAsync_Loans_DoNotAffectOperatingOrInvestingTotals_WhenOutOfYear()
    {
        FakeTxRepo txRepo = new();
        txRepo.Add(new Transaction(new DateTime(2026, 1, 10), "Salary", new Money(1000, "EUR"), TransactionCategory.INCOME));
        FakeLoanRepository loanRepo = new();
        FakeLoanMovementRepository movementRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(new Loan(loanId, "Berta", LoanDirection.Borrowed, new Money(5000, "EUR"), new DateTime(2025, 3, 1)));
        movementRepo.Add(CreateLoanMovement(loanId, 5000, new DateTime(2025, 3, 1), LoanMovementType.Disbursement, TransactionCategory.LOAN_IN));
        movementRepo.Add(CreateLoanMovement(loanId, 500, new DateTime(2025, 6, 1), LoanMovementType.Repayment, TransactionCategory.LOAN_OUT));
        LoanQuery loanQuery = new(loanRepo, movementRepo);
        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery(), loanQuery, movementRepo);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        // Loan movements in 2025 are outside the 2026 YTD window: they must not leak into 2026 Internal totals.
        Assert.Equal(1000, dashboard.Cash.OperatingYtd.Income);
        Assert.Equal(0, dashboard.Cash.InvestingYtd.NetInvestedCash);
        Assert.Equal(0, dashboard.Cash.InternalYtd.Deposits);
        Assert.Equal(0, dashboard.Cash.InternalYtd.Transfers);
        Assert.Equal(0, dashboard.Cash.InternalYtd.LoanIn);
        Assert.Equal(0, dashboard.Cash.InternalYtd.LoanOut);
        Assert.Equal(0, dashboard.Cash.InternalYtd.LoanNet);
        Assert.NotNull(dashboard.Cash.LoansYtd);
    }

    [Fact]
    public async Task GetAsync_LoansYtd_IsNull_WhenNoLoanQuery()
    {
        DashboardQuery query = new(new FakeTxRepo(), new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery());

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Null(dashboard.Cash.LoansYtd);
    }

    [Fact]
    public async Task GetAsync_LoansYtd_IsNull_WhenNoLoansExist()
    {
        LoanQuery loanQuery = new(new FakeLoanRepository(), new FakeLoanMovementRepository());
        DashboardQuery query = new(new FakeTxRepo(), new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery(), loanQuery);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.Null(dashboard.Cash.LoansYtd);
    }

    [Fact]
    public async Task GetAsync_Loans_AreSeparateBucket_WhenLent()
    {
        FakeLoanRepository loanRepo = new();
        FakeLoanMovementRepository movementRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(new Loan(loanId, "Pere", LoanDirection.Lent, new Money(2000, "EUR"), new DateTime(2026, 1, 10)));
        movementRepo.Add(CreateLoanMovement(loanId, 2000, new DateTime(2026, 1, 10), LoanMovementType.Disbursement, TransactionCategory.LOAN_OUT));
        movementRepo.Add(CreateLoanMovement(loanId, 800, new DateTime(2026, 2, 1), LoanMovementType.Repayment, TransactionCategory.LOAN_IN));
        LoanQuery loanQuery = new(loanRepo, movementRepo);
        DashboardQuery query = new(new FakeTxRepo(), new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery(), loanQuery, movementRepo);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.NotNull(dashboard.Cash.LoansYtd);
        Assert.Equal(2000, dashboard.Cash.LoansYtd.Disbursed);
        Assert.Equal(800, dashboard.Cash.LoansYtd.Repaid);
        Assert.Equal(1200, dashboard.Cash.LoansYtd.NetOutstanding);

        // Lent loans: disbursement goes out (LOAN_OUT), repayment comes in (LOAN_IN).
        Assert.Equal(0, dashboard.Cash.InternalYtd.Deposits);
        Assert.Equal(0, dashboard.Cash.InternalYtd.Transfers);
        Assert.Equal(800, dashboard.Cash.InternalYtd.LoanIn);
        Assert.Equal(2000, dashboard.Cash.InternalYtd.LoanOut);
        Assert.Equal(-1200, dashboard.Cash.InternalYtd.LoanNet);
    }

    private static LoanMovement CreateLoanMovement(Guid loanId, decimal amount, DateTime date, LoanMovementType type, TransactionCategory category)
    {
        Transaction transaction = new(date, "Loan movement", new Money(amount, "EUR"), category);
        return new LoanMovement(Guid.NewGuid(), loanId, transaction, type);
    }

    private static AssetTransaction CreateAsset(string symbol, DateTime date, decimal quantity, decimal amount, AssetTransactionType type)
    {
        Transaction transaction = new(date, "Test " + symbol, new Money(amount, "EUR"), TransactionCategory.EXPENSE);
        return new AssetTransaction(transaction, symbol, quantity, type);
    }

    private static OptionTransaction CreateOption(string symbol, DateTime date, decimal amount, AssetTransactionType type)
    {
        TransactionCategory category = type == AssetTransactionType.Buy
            ? TransactionCategory.INVESTMENT
            : TransactionCategory.DIVESTMENT;
        Transaction transaction = new(date, "OPT " + symbol, new Money(amount, "EUR"), category);
        return new OptionTransaction(transaction, symbol, "ISIN", 1, type);
    }

    private static Transaction CreateFxLeg(DateTime date, string description, decimal amount, string currency, Guid pairId, FxLeg leg)
    {
        Transaction transaction = new(date, description, new Money(amount, currency), TransactionCategory.FX_CONVERSION);
        transaction.SetFxPair(pairId, leg);
        return transaction;
    }

    private sealed class FakeTxRepo : ITransactionRepository
    {
        private readonly List<Transaction> _transactions = new();

        public void Add(Transaction transaction) => this._transactions.Add(transaction);
        public void Initialize(IEnumerable<Transaction> transactions) => this._transactions.Clear();
        public void AddOrUpdate(Transaction transaction) => this._transactions.Add(transaction);
        public IEnumerable<Transaction> GetAll() => this._transactions;
        public bool Delete(Transaction transaction) => this._transactions.Remove(transaction);
        public int DeleteByYear(int year) => this._transactions.RemoveAll(t => t.Date.Year == year);

        public void Modify(Func<List<Transaction>, bool> change) => throw new NotImplementedException();
    }

    private sealed class FakePfRepo : IPortfolioRepository
    {
        private readonly List<AssetTransaction> _transactions = new();

        public void Add(AssetTransaction transaction) => this._transactions.Add(transaction);
        public void AddOrUpdate(AssetTransaction assetTransaction) => this._transactions.Add(assetTransaction);
        public IEnumerable<AssetTransaction> GetAssetTransactions(string symbol) =>
            this._transactions.Where(t => t.Symbol == symbol);
        public IEnumerable<AssetTransaction> GetAllTransactions() => this._transactions;
        public bool Delete(Guid transactionId) => this._transactions.RemoveAll(t => t.Transaction.Id == transactionId) > 0;
        public void Initialize(IEnumerable<AssetTransaction> transactions) => this._transactions.Clear();
        public int DeleteByYear(int year) => this._transactions.RemoveAll(t => t.Transaction.Date.Year == year);

        public void Modify(Func<List<AssetTransaction>, bool> change) => throw new NotImplementedException();
    }

    private sealed class FakeOptionRepo : IOptionTransactionRepository
    {
        private readonly List<OptionTransaction> _transactions = new();

        public void Add(OptionTransaction transaction) => this._transactions.Add(transaction);
        public void Update(OptionTransaction transaction) => this._transactions.RemoveAll(t => t.Transaction.Id == transaction.Transaction.Id);
        public IEnumerable<OptionTransaction> GetAll() => this._transactions;
        public bool Delete(Guid id) => this._transactions.RemoveAll(t => t.Transaction.Id == id) > 0;
        public int DeleteByYear(int year) => this._transactions.RemoveAll(t => t.Transaction.Date.Year == year);
        public void Initialize(IEnumerable<OptionTransaction> transactions) => this._transactions.Clear();

        public void Modify(Func<List<OptionTransaction>, bool> change) => throw new NotImplementedException();
    }

    [Fact]
    public async Task GetAsync_ShouldAddDataQualityAlert_WhenValidationHasErrors()
    {
        FakeTxRepo txRepo = new();
        FakeValidationQuery validation = new(1, 0);

        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), validation);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        DashboardAlertDto alert = Assert.Single(dashboard.Alerts);
        Assert.Equal("error", alert.Severity);
        Assert.Equal("DATA_QUALITY", alert.Code);
        Assert.Equal("/data-quality", alert.Link);
    }

    [Fact]
    public async Task GetAsync_ShouldAddDataQualityAlert_WhenValidationHasWarnings()
    {
        FakeTxRepo txRepo = new();
        FakeValidationQuery validation = new(0, 2);

        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), validation);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        DashboardAlertDto alert = Assert.Single(dashboard.Alerts);
        Assert.Equal("warning", alert.Severity);
        Assert.Equal("DATA_QUALITY", alert.Code);
    }

    [Fact]
    public async Task GetAsync_ShouldNotAddDataQualityAlert_WhenValidationClean()
    {
        FakeTxRepo txRepo = new();
        FakeValidationQuery validation = new(0, 0);

        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), validation);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.DoesNotContain(dashboard.Alerts, a => a.Code == "DATA_QUALITY");
    }

    [Fact]
    public async Task GetAsync_ShouldAddLoanDuplicateAlert_WhenManualDepositMatchesLoanDisbursement()
    {
        FakeTxRepo txRepo = new();
        txRepo.Add(new Transaction(new DateTime(2026, 3, 1), "Manual loan deposit", new Money(5000, "EUR"), TransactionCategory.DEPOSIT));
        FakeLoanRepository loanRepo = new();
        FakeLoanMovementRepository movementRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(new Loan(loanId, "Berta", LoanDirection.Borrowed, new Money(5000, "EUR"), new DateTime(2026, 3, 1)));
        movementRepo.Add(CreateLoanMovement(loanId, 5000, new DateTime(2026, 3, 1), LoanMovementType.Disbursement, TransactionCategory.LOAN_IN));
        LoanQuery loanQuery = new(loanRepo, movementRepo);
        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery(), loanQuery, movementRepo);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        DashboardAlertDto alert = Assert.Single(dashboard.Alerts);
        Assert.Equal("warning", alert.Severity);
        Assert.Equal("LOAN_MANUAL_DUPLICATE", alert.Code);
        Assert.Equal(5000, dashboard.Cash.InternalYtd.Deposits);
        Assert.Equal(5000, dashboard.Cash.InternalYtd.LoanIn);
    }

    [Fact]
    public async Task GetAsync_ShouldAddLoanDuplicateAlert_WhenManualTransferMatchesLoanRepayment()
    {
        FakeTxRepo txRepo = new();
        txRepo.Add(new Transaction(new DateTime(2026, 6, 1), "Manual repayment", new Money(500, "EUR"), TransactionCategory.TRANSFER));
        FakeLoanRepository loanRepo = new();
        FakeLoanMovementRepository movementRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(new Loan(loanId, "Berta", LoanDirection.Borrowed, new Money(5000, "EUR"), new DateTime(2026, 3, 1)));
        movementRepo.Add(CreateLoanMovement(loanId, 500, new DateTime(2026, 6, 1), LoanMovementType.Repayment, TransactionCategory.LOAN_OUT));
        LoanQuery loanQuery = new(loanRepo, movementRepo);
        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery(), loanQuery, movementRepo);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        DashboardAlertDto alert = Assert.Single(dashboard.Alerts);
        Assert.Equal("LOAN_MANUAL_DUPLICATE", alert.Code);
        Assert.Contains("/transactions?ids=", alert.Link);
    }

    [Fact]
    public async Task GetAsync_ShouldNotAddLoanDuplicateAlert_WhenManualTransactionDiffersInAmount()
    {
        FakeTxRepo txRepo = new();
        txRepo.Add(new Transaction(new DateTime(2026, 3, 1), "Manual deposit", new Money(3000, "EUR"), TransactionCategory.DEPOSIT));
        FakeLoanRepository loanRepo = new();
        FakeLoanMovementRepository movementRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(new Loan(loanId, "Berta", LoanDirection.Borrowed, new Money(5000, "EUR"), new DateTime(2026, 3, 1)));
        movementRepo.Add(CreateLoanMovement(loanId, 5000, new DateTime(2026, 3, 1), LoanMovementType.Disbursement, TransactionCategory.LOAN_IN));
        LoanQuery loanQuery = new(loanRepo, movementRepo);
        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery(), loanQuery, movementRepo);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.DoesNotContain(dashboard.Alerts, a => a.Code == "LOAN_MANUAL_DUPLICATE");
    }

    [Fact]
    public async Task GetAsync_ShouldNotAddLoanDuplicateAlert_WhenManualTransactionDiffersInDate()
    {
        FakeTxRepo txRepo = new();
        txRepo.Add(new Transaction(new DateTime(2026, 3, 2), "Manual deposit", new Money(5000, "EUR"), TransactionCategory.DEPOSIT));
        FakeLoanRepository loanRepo = new();
        FakeLoanMovementRepository movementRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(new Loan(loanId, "Berta", LoanDirection.Borrowed, new Money(5000, "EUR"), new DateTime(2026, 3, 1)));
        movementRepo.Add(CreateLoanMovement(loanId, 5000, new DateTime(2026, 3, 1), LoanMovementType.Disbursement, TransactionCategory.LOAN_IN));
        LoanQuery loanQuery = new(loanRepo, movementRepo);
        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery(), loanQuery, movementRepo);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.DoesNotContain(dashboard.Alerts, a => a.Code == "LOAN_MANUAL_DUPLICATE");
    }

    [Fact]
    public async Task GetAsync_ShouldNotAddLoanDuplicateAlert_WhenCashDirectionsOppose()
    {
        FakeTxRepo txRepo = new();
        txRepo.Add(new Transaction(new DateTime(2026, 3, 1), "Manual transfer out", new Money(5000, "EUR"), TransactionCategory.TRANSFER));
        FakeLoanRepository loanRepo = new();
        FakeLoanMovementRepository movementRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(new Loan(loanId, "Berta", LoanDirection.Borrowed, new Money(5000, "EUR"), new DateTime(2026, 3, 1)));
        movementRepo.Add(CreateLoanMovement(loanId, 5000, new DateTime(2026, 3, 1), LoanMovementType.Disbursement, TransactionCategory.LOAN_IN));
        LoanQuery loanQuery = new(loanRepo, movementRepo);
        DashboardQuery query = new(txRepo, new FakePfRepo(), new FakeOptionRepo(), new FakeValidationQuery(), loanQuery, movementRepo);

        DashboardDto dashboard = await query.GetAsync(AsOf);

        Assert.DoesNotContain(dashboard.Alerts, a => a.Code == "LOAN_MANUAL_DUPLICATE");
    }

    private sealed class FakeValidationQuery : IValidationQuery
    {
        private readonly int _errorCount;
        private readonly int _warningCount;

        public FakeValidationQuery(int errorCount = 0, int warningCount = 0)
        {
            this._errorCount = errorCount;
            this._warningCount = warningCount;
        }

        public ValidationResult ValidateAll() => new ValidationResult(
            this._errorCount == 0,
            Enumerable.Range(0, this._errorCount).Select(_ => new ValidationError("FIELD", "error", "error")).ToList(),
            Enumerable.Range(0, this._warningCount).Select(_ => new ValidationError("FIELD", "warning", "warning")).ToList());
    }
}