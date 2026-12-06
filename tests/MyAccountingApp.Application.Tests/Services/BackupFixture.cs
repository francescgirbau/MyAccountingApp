using MyAccountingApp.Application.Services;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Application.Tests.Services;

/// <summary>
/// A data directory with the seven fact files backed by the real repositories and a throwaway vault.
/// </summary>
internal sealed class BackupFixture : IDisposable
{
    public static readonly Guid TransactionId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid LoanId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid MovementId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid CashAccountId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly Guid PropertyAccountId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    public static readonly Guid RuleId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    public static readonly Guid CheckpointId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    public static readonly Guid AssetId = Guid.Parse("88888888-8888-8888-8888-888888888888");

    private readonly string _root = System.IO.Directory.CreateTempSubdirectory("backup-").FullName;

    public BackupFixture(IVaultService? vault = null, TimeProvider? time = null)
    {
        this.DataDirectory = Path.Combine(this._root, "data");
        Directory.CreateDirectory(this.DataDirectory);
        this.Vault = vault ?? CreateVault(this._root);
        this.Transactions = new JsonTransactionRepository(this.PathOf("transactions.json"), this.Vault);
        this.Portfolio = new JsonPortfolioRepository(this.PathOf("portfolio.json"), this.Vault);
        this.Options = new JsonOptionTransactionRepository(this.PathOf("options.json"), this.Vault);
        this.Loans = new JsonLoanRepository(this.PathOf("loans.json"), this.Vault);
        this.LoanMovements = new JsonLoanMovementRepository(this.PathOf("loan-movements.json"), this.Vault);
        this.Accounts = new JsonAccountRepository(this.PathOf("accounts.json"), this.Vault);
        this.Balances = new JsonBalanceRepository(this.PathOf("balances.json"), this.Vault);
        this.Service = new BackupService(
            this.Vault,
            this.Transactions,
            this.Portfolio,
            this.Options,
            this.Loans,
            this.LoanMovements,
            this.Accounts,
            this.Balances,
            new DataFilesSnapshot(this.DataDirectory, this.Vault, time));
    }

    public string DataDirectory { get; }

    public IVaultService Vault { get; }

    public ITransactionRepository Transactions { get; }

    public IPortfolioRepository Portfolio { get; }

    public IOptionTransactionRepository Options { get; }

    public ILoanRepository Loans { get; }

    public ILoanMovementRepository LoanMovements { get; }

    public IAccountRepository Accounts { get; }

    public IBalanceRepository Balances { get; }

    public BackupService Service { get; }

    public string PathOf(string fileName) => Path.Combine(this.DataDirectory, fileName);

    public string StoredPathOf(string fileName) => EncryptedJsonFileStorage.GetStoredPath(this.PathOf(fileName), this.Vault);

    public void Dispose()
    {
        Directory.Delete(this._root, recursive: true);
    }

    /// <summary>
    /// Fills every section with the fixed sample data of the golden backup.
    /// </summary>
    public void FillWithSample()
    {
        Transaction cash = new(TransactionId, new DateTime(2024, 3, 15), "Nòmina març", new Money(2500.50m, "EUR"), TransactionCategory.INCOME, "bank-fictici.csv");
        Transaction buy = new(Guid.Parse("99999999-9999-9999-9999-999999999999"), new DateTime(2024, 2, 12), "Compra FAKE", new Money(1234.5678m, "USD"), TransactionCategory.INVESTMENT, "broker-fictici.csv");
        this.Transactions.Initialize(new[] { cash });
        this.Portfolio.Initialize(new[] { new AssetTransaction(buy, "FAKE", 12.345m, AssetTransactionType.Buy, "broker-fictici.csv") });
        Transaction option = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), new DateTime(2024, 4, 2), "Opció FAKE", new Money(87.25m, "USD"), TransactionCategory.INVESTMENT, "broker-fictici.csv");
        this.Options.Initialize(new[] { new OptionTransaction(option, "FAKE 240621C00100000", "US0000000001", 2m, AssetTransactionType.Buy) });
        this.Loans.Initialize(new[] { new Loan(LoanId, "Germà", LoanDirection.Lent, new Money(1500m, "EUR"), new DateTime(2023, 9, 1), "Sense interès") });
        Transaction repayment = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"), new DateTime(2024, 1, 10), "Retorn parcial", new Money(300m, "EUR"), TransactionCategory.LOAN_IN, "Loan");
        this.LoanMovements.Initialize(new[] { new LoanMovement(MovementId, LoanId, repayment, LoanMovementType.Repayment) });
        this.Accounts.Initialize(new AccountBook
        {
            Accounts = new List<Account>
            {
                new(CashAccountId, "Compte nòmina", "Banc fictici", AccountKind.Cash, "EUR"),
                new(PropertyAccountId, "Pis", null, AccountKind.Property, "EUR", 50m, new DateTime(2020, 5, 1), null, "WOZ"),
            },
            Rules = new List<SourceRule> { new(RuleId, "bank-fictici*", CashAccountId) },
        });
        this.Balances.Initialize(new[]
        {
            new BalanceCheckpoint(CheckpointId, PropertyAccountId, new DateTime(2026, 1, 1), 410000.75m, "EUR", BalanceOrigin.Manual, null, "WOZ 2026"),
        });
    }

    /// <summary>
    /// Asserts that the sample data is in every repository, with the concrete values it was built with.
    /// </summary>
    public void AssertSample()
    {
        Transaction cash = Assert.Single(this.Transactions.GetAll());
        Assert.Equal(TransactionId, cash.Id);
        Assert.Equal(new DateTime(2024, 3, 15), cash.Date);
        Assert.Equal("Nòmina març", cash.Description);
        Assert.Equal(2500.50m, cash.Money.Amount);
        Assert.Equal("EUR", cash.Money.Currency);
        Assert.Equal(TransactionCategory.INCOME, cash.Category);
        Assert.Equal("bank-fictici.csv", cash.Source);

        AssetTransaction lot = Assert.Single(this.Portfolio.GetAllTransactions());
        Assert.Equal("FAKE", lot.Symbol);
        Assert.Equal(12.345m, lot.Quantity);
        Assert.Equal(1234.5678m, lot.Transaction.Money.Amount);
        Assert.Equal("USD", lot.Transaction.Money.Currency);
        Assert.Equal(AssetTransactionType.Buy, lot.Type);
        Assert.Equal("broker-fictici.csv", lot.Source);

        OptionTransaction option = Assert.Single(this.Options.GetAll());
        Assert.Equal("FAKE 240621C00100000", option.Symbol);
        Assert.Equal("US0000000001", option.Isin);
        Assert.Equal(2m, option.Quantity);
        Assert.Equal(87.25m, option.Transaction.Money.Amount);

        Loan loan = Assert.Single(this.Loans.GetAll());
        Assert.Equal(LoanId, loan.Id);
        Assert.Equal("Germà", loan.Counterparty);
        Assert.Equal(LoanDirection.Lent, loan.Direction);
        Assert.Equal(1500m, loan.Principal.Amount);
        Assert.Equal(new DateTime(2023, 9, 1), loan.StartDate);
        Assert.Equal("Sense interès", loan.Notes);
        Assert.False(loan.IsClosed);

        LoanMovement movement = Assert.Single(this.LoanMovements.GetAll());
        Assert.Equal(MovementId, movement.Id);
        Assert.Equal(LoanId, movement.LoanId);
        Assert.Equal(LoanMovementType.Repayment, movement.Type);
        Assert.Equal(300m, movement.Transaction.Money.Amount);
        Assert.Equal(TransactionCategory.LOAN_IN, movement.Transaction.Category);

        AccountBook book = this.Accounts.Get();
        Assert.Equal(2, book.Accounts.Count);
        Account house = book.Accounts.Single(a => a.Id == PropertyAccountId);
        Assert.Equal("Pis", house.Name);
        Assert.Equal(AccountKind.Property, house.Kind);
        Assert.Equal(50m, house.OwnershipPercent);
        Assert.Equal(new DateTime(2020, 5, 1), house.OpenedOn);
        Assert.Equal("WOZ", house.Notes);
        Account bank = book.Accounts.Single(a => a.Id == CashAccountId);
        Assert.Equal("Banc fictici", bank.Institution);
        SourceRule rule = Assert.Single(book.Rules);
        Assert.Equal("bank-fictici*", rule.Pattern);
        Assert.Equal(CashAccountId, rule.AccountId);

        BalanceCheckpoint checkpoint = Assert.Single(this.Balances.GetAll());
        Assert.Equal(CheckpointId, checkpoint.Id);
        Assert.Equal(PropertyAccountId, checkpoint.AccountId);
        Assert.Equal(new DateTime(2026, 1, 1), checkpoint.Date);
        Assert.Equal(410000.75m, checkpoint.Amount);
        Assert.Equal(BalanceOrigin.Manual, checkpoint.Origin);
        Assert.Equal("WOZ 2026", checkpoint.Note);
    }

    private static IVaultService CreateVault(string directory)
    {
        VaultService vault = new(directory);
        vault.Initialize("backup-test-vault-password");
        return vault;
    }
}
