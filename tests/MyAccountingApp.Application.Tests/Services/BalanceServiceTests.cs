using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Core.Imports.AbnAmro;
using MyAccountingApp.Core.Imports.Common;
using MyAccountingApp.Core.Imports.Revolut;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public sealed class BalanceServiceTests : IDisposable
{
    private const string AbnHeader = "accountNumber,mutationcode,transactiondate,valuedate,startsaldo,endsaldo,amount,description";
    private const string DegiroHeader = "Fecha,Hora,Fecha valor,Producto,ISIN,Descripción,Tipo,Variación,,Saldo,,ID Orden";

    private readonly string _directory = Directory.CreateTempSubdirectory("balance-service-").FullName;
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeBalanceRepository _balances = new();
    private readonly InMemoryTransactionRepository _transactions = new();
    private readonly Account _abn = new(Guid.Parse("70000000-0000-0000-0000-000000000001"), "ABN AMRO corrent", "ABN AMRO", AccountKind.Cash, "EUR");
    private readonly Account _revolut = new(Guid.Parse("70000000-0000-0000-0000-000000000002"), "Revolut", "Revolut", AccountKind.Cash, "EUR");
    private readonly Account _broker = new(Guid.Parse("70000000-0000-0000-0000-000000000003"), "Degiro", "Degiro", AccountKind.Brokerage, "EUR");

    public BalanceServiceTests()
    {
        this._accounts.Initialize(new AccountBook
        {
            Accounts = new List<Account> { this._abn, this._revolut, this._broker },
            Rules = new List<SourceRule>
            {
                new(Guid.NewGuid(), "ABN_*.csv", this._abn.Id),
                new(Guid.NewGuid(), "Account (?).csv", this._revolut.Id),
                new(Guid.NewGuid(), "Degiro_*.csv", this._broker.Id),
            },
        });
    }

    private BalanceService Service => new(this._balances, this._accounts, this._transactions, new BalanceCsvReader());

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    private static SaveBalanceCheckpointRequest Request(DateTime date, decimal amount, string currency = "EUR", string? note = null) =>
        new(date, amount, currency, note);

    private static Transaction Tx(string? source, DateTime date, decimal amount, TransactionCategory category, string currency = "EUR") =>
        new(date, "Moviment", new Money(amount, currency), category, source);

    private string WriteAbn(string name, params string[] rows)
    {
        string path = Path.Combine(this._directory, name);
        File.WriteAllLines(path, new[] { AbnHeader }.Concat(rows));
        return path;
    }

    private AccountBalanceDto BalanceOf(Guid accountId, DateTime asOf) =>
        this.Service.GetAccountBalance(accountId, asOf) ?? throw new InvalidOperationException("The account does not exist.");

    private BalanceCheckpointDto Created(Guid accountId, SaveBalanceCheckpointRequest request) =>
        this.Service.CreateCheckpoint(accountId, request) ?? throw new InvalidOperationException("The account does not exist.");

    private BalanceCheckpointDto Updated(Guid id, SaveBalanceCheckpointRequest request) =>
        this.Service.UpdateCheckpoint(id, request) ?? throw new InvalidOperationException("The checkpoint does not exist.");

    private async Task<BalanceImportDto> Imported(string filePath, string source, bool dryRun) =>
        await this.Service.ImportFileAsync(filePath, source, dryRun) ?? throw new InvalidOperationException("The file carries no balance.");

    private void Store(BalanceCheckpoint checkpoint) =>
        this._balances.Modify(all =>
        {
            all.Add(checkpoint);
            return true;
        });

    [Fact]
    public void GetAccountBalance_IsNull_WhenTheAccountDoesNotExist()
    {
        Assert.Null(this.Service.GetAccountBalance(Guid.NewGuid(), new DateTime(2025, 2, 28)));
    }

    [Fact]
    public void GetAccountBalance_HasNothing_ForAnAccountWithoutCheckpoints()
    {
        AccountBalanceDto balance = this.BalanceOf(this._abn.Id, new DateTime(2025, 2, 28));

        Assert.Empty(balance.Balances);
        Assert.Empty(balance.Checkpoints);
    }

    [Fact]
    public void GetAccountBalance_ReadsRealAndCalculatedPerCurrency_WithOnlyTheTransactionsOfTheAccount()
    {
        // ABN, EUR: anchor 1000.00 at 01-31; -100 on 02-01 and +250.50 on 02-10 come after it, -40 on 01-31 does not.
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 1, 31), 40m, TransactionCategory.EXPENSE));
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 2, 1), 100m, TransactionCategory.EXPENSE));
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 2, 10), 250.50m, TransactionCategory.INCOME));

        // ABN, USD: anchor 8 at 02-20; the +10 of 02-05 is before it.
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 2, 5), 10m, TransactionCategory.INCOME, "USD"));

        // Not ABN's: another account, and a source no rule covers.
        this._transactions.AddOrUpdate(Tx("Account (1).csv", new DateTime(2025, 2, 2), 999m, TransactionCategory.EXPENSE));
        this._transactions.AddOrUpdate(Tx("unknown.csv", new DateTime(2025, 2, 2), 5m, TransactionCategory.EXPENSE));
        this._transactions.AddOrUpdate(Tx(null, new DateTime(2025, 2, 2), 7m, TransactionCategory.EXPENSE));

        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 31), 1000.00m, "EUR", "extracte"));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 2, 20), 8m, "USD"));

        AccountBalanceDto balance = this.BalanceOf(this._abn.Id, new DateTime(2025, 2, 28));

        Assert.Equal(new DateTime(2025, 2, 28), balance.AsOf);
        Assert.Equal(2, balance.Balances.Count);
        CurrencyBalanceDto eur = balance.Balances[0];
        Assert.Equal(("EUR", 1000.00m, new DateTime(2025, 1, 31), 1150.50m), (eur.Currency, eur.RealAmount, eur.RealDate, eur.CalculatedAmount));
        CurrencyBalanceDto usd = balance.Balances[1];
        Assert.Equal(("USD", 8m, new DateTime(2025, 2, 20), 8m), (usd.Currency, usd.RealAmount, usd.RealDate, usd.CalculatedAmount));
    }

    [Fact]
    public void GetAccountBalance_HasNoRealNorCalculatedBalance_BeforeTheFirstCheckpoint()
    {
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 31), 1000m));

        CurrencyBalanceDto eur = Assert.Single(this.BalanceOf(this._abn.Id, new DateTime(2025, 1, 30)).Balances);

        Assert.Null(eur.RealAmount);
        Assert.Null(eur.RealDate);
        Assert.Null(eur.CalculatedAmount);
    }

    [Fact]
    public void GetAccountBalance_MarksEachCheckpointAsMatchingOrNot()
    {
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 2, 1), 100m, TransactionCategory.EXPENSE));
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 2, 10), 250.50m, TransactionCategory.INCOME));
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 2, 28), 60.25m, TransactionCategory.EXPENSE));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 31), 1000.00m));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 2, 28), 1090.25m));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 3, 31), 1200.00m));

        List<BalanceCheckpointDto> checkpoints = this.BalanceOf(this._abn.Id, new DateTime(2025, 4, 1)).Checkpoints;

        Assert.Equal(new bool?[] { true, true, false }, checkpoints.Select(c => c.Matches));
        Assert.Equal(new decimal?[] { 1000.00m, 1090.25m, 1090.25m }, checkpoints.Select(c => c.CalculatedAmount));
        Assert.Equal(109.75m, checkpoints[2].Difference);
    }

    [Fact]
    public void CreateCheckpoint_StoresAManualCheckpointWithItsEvaluation()
    {
        BalanceCheckpointDto created = this.Created(this._abn.Id, Request(new DateTime(2025, 1, 31, 10, 0, 0), 1000.00m, "eur", " extracte "));

        Assert.Equal(this._abn.Id, created.AccountId);
        Assert.Equal(new DateTime(2025, 1, 31), created.Date);
        Assert.Equal("EUR", created.Currency);
        Assert.Equal("Manual", created.Origin);
        Assert.Null(created.SourceRef);
        Assert.Equal("extracte", created.Note);
        Assert.True(created.Matches);
        Assert.Single(this._balances.GetAll());
    }

    [Fact]
    public void CreateCheckpoint_IsNull_ForAnUnknownAccount()
    {
        Assert.Null(this.Service.CreateCheckpoint(Guid.NewGuid(), Request(new DateTime(2025, 1, 31), 1m)));
        Assert.Empty(this._balances.GetAll());
    }

    [Fact]
    public void CreateCheckpoint_Throws_ForAnAccountThatCannotKeepBalances()
    {
        Account funds = this.AddAccount(AccountKind.Funds);

        Assert.Throws<ArgumentException>(() => this.Service.CreateCheckpoint(funds.Id, Request(new DateTime(2025, 1, 31), 1m)));
        Assert.Empty(this._balances.GetAll());
    }

    private Account AddAccount(AccountKind kind, string currency = "EUR", Guid? loanId = null)
    {
        Account account = new(Guid.NewGuid(), kind.ToString(), null, kind, currency, loanId: loanId);
        this._accounts.Modify(book =>
        {
            book.Accounts.Add(account);
            return true;
        });
        return account;
    }

    [Theory]
    [InlineData(AccountKind.Property)]
    [InlineData(AccountKind.Liability)]
    [InlineData(AccountKind.Crypto)]
    public void CreateCheckpoint_KeepsAManualValue_ForAPropertyALiabilityOrACryptoAccount(AccountKind kind)
    {
        Account account = this.AddAccount(kind);

        BalanceCheckpointDto created = this.Created(account.Id, Request(new DateTime(2026, 1, 1), 425000m, note: "WOZ 2026"));

        Assert.Equal(("Manual", 425000m, "WOZ 2026"), (created.Origin, created.Amount, created.Note));
        Assert.Single(this._balances.GetAll());
    }

    [Fact]
    public void CreateCheckpoint_Throws_ForAFundsAccount()
    {
        Account account = this.AddAccount(AccountKind.Funds);

        Assert.Throws<ArgumentException>(() => this.Service.CreateCheckpoint(account.Id, Request(new DateTime(2026, 1, 1), 1m)));
        Assert.Empty(this._balances.GetAll());
    }

    [Fact]
    public void CreateCheckpoint_Throws_ForAValueInAnotherCurrencyThanThePropertyOrLiability()
    {
        Account flat = this.AddAccount(AccountKind.Property);

        Assert.Throws<ArgumentException>(() => this.Service.CreateCheckpoint(flat.Id, Request(new DateTime(2026, 1, 1), 1m, "USD")));
        Assert.Empty(this._balances.GetAll());

        // A cash account still keeps balances in any currency.
        this.Created(this._abn.Id, Request(new DateTime(2026, 1, 1), 1m, "USD"));
    }

    [Fact]
    public void CreateCheckpoint_ForACryptoAccount_KeepsTheQuantityOfCoinsInTheCoinOfTheAccount()
    {
        Account ledger = this.AddAccount(AccountKind.Crypto, currency: "BTC");

        BalanceCheckpointDto created = this.Created(ledger.Id, Request(new DateTime(2026, 1, 1), 0.12345678m, "BTC", "Ledger"));

        Assert.Equal((0.12345678m, "BTC", "Manual"), (created.Amount, created.Currency, created.Origin));
        Assert.Throws<ArgumentException>(() => this.Service.CreateCheckpoint(ledger.Id, Request(new DateTime(2026, 2, 1), 1m, "EUR")));
        Assert.Single(this._balances.GetAll());
    }

    [Fact]
    public void CreateCheckpoint_Throws_ForALiabilityThatFollowsALoan()
    {
        Account father = this.AddAccount(AccountKind.Liability, loanId: Guid.NewGuid());

        Assert.Throws<ArgumentException>(() => this.Service.CreateCheckpoint(father.Id, Request(new DateTime(2026, 1, 1), 1m)));
        Assert.Empty(this._balances.GetAll());
    }

    [Fact]
    public void UpdateCheckpoint_ChangesAValueOfAPropertyInItsCurrency_AndRefusesAnotherCurrencyOrALink()
    {
        Account flat = this.AddAccount(AccountKind.Property);
        Account mortgage = this.AddAccount(AccountKind.Liability);
        BalanceCheckpointDto value = this.Created(flat.Id, Request(new DateTime(2026, 1, 1), 425000m));
        BalanceCheckpointDto debt = this.Created(mortgage.Id, Request(new DateTime(2026, 1, 1), 300000m));

        BalanceCheckpointDto changed = this.Updated(value.Id, Request(new DateTime(2026, 1, 1), 430000m, note: "WOZ 2026"));
        Assert.Equal((430000m, "WOZ 2026"), (changed.Amount, changed.Note));
        Assert.Throws<ArgumentException>(() => this.Service.UpdateCheckpoint(value.Id, Request(new DateTime(2026, 1, 1), 1m, "USD")));

        // The mortgage is linked to a loan afterwards: its stored entries cannot be edited any more.
        this._accounts.Modify(book =>
        {
            book.Accounts.Remove(mortgage);
            book.Accounts.Add(new Account(mortgage.Id, mortgage.Name, null, AccountKind.Liability, "EUR", loanId: Guid.NewGuid()));
            return true;
        });
        Assert.Throws<ArgumentException>(() => this.Service.UpdateCheckpoint(debt.Id, Request(new DateTime(2026, 1, 1), 1m)));
        Assert.Equal(300000m, this._balances.GetAll().Single(c => c.Id == debt.Id).Amount);
    }

    [Fact]
    public void CreateCheckpoint_Throws_WhenTheDayAlreadyHasAValueOfAProperty()
    {
        Account flat = this.AddAccount(AccountKind.Property);
        this.Created(flat.Id, Request(new DateTime(2026, 1, 1), 425000m));

        Assert.Throws<ArgumentException>(() => this.Service.CreateCheckpoint(flat.Id, Request(new DateTime(2026, 1, 1), 1m)));
    }

    [Fact]
    public void DeleteCheckpoint_DeletesTheValueOfAProperty()
    {
        Account flat = this.AddAccount(AccountKind.Property);
        BalanceCheckpointDto value = this.Created(flat.Id, Request(new DateTime(2026, 1, 1), 425000m));

        Assert.True(this.Service.DeleteCheckpoint(value.Id));
        Assert.Empty(this._balances.GetAll());
    }

    [Fact]
    public void GetMismatchWarnings_NeverWarnsAboutThePropertiesAndLiabilities()
    {
        Account flat = this.AddAccount(AccountKind.Property);
        this.Created(flat.Id, Request(new DateTime(2025, 1, 1), 400000m));
        this.Created(flat.Id, Request(new DateTime(2026, 1, 1), 425000m));

        Assert.Empty(this.Service.GetMismatchWarnings());
    }

    [Fact]
    public void CreateCheckpoint_Throws_ForAnInvalidCurrency()
    {
        Assert.Throws<ArgumentException>(() => this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 31), 1m, "EU")));
        Assert.Empty(this._balances.GetAll());
    }

    [Fact]
    public void CreateCheckpoint_Throws_WhenTheDayAndCurrencyAlreadyHaveAManualOne_ButNotForAnotherCurrencyOrAFileOne()
    {
        this.Store(new BalanceCheckpoint(Guid.NewGuid(), this._abn.Id, new DateTime(2025, 1, 31), 5m, "EUR", BalanceOrigin.Csv, "ABN_2025.csv"));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 31), 1000m));

        Assert.Throws<ArgumentException>(() => this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 31), 2000m)));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 31), 2000m, "USD"));

        Assert.Equal(3, this._balances.GetAll().Count);
    }

    [Fact]
    public void UpdateCheckpoint_ReplacesTheFieldsOfAManualCheckpoint()
    {
        Guid id = this.Created(this._abn.Id, Request(new DateTime(2025, 1, 31), 1000m)).Id;

        BalanceCheckpointDto updated = this.Updated(id, Request(new DateTime(2025, 2, 1), 1234.56m, "USD", "corregit"));

        Assert.Equal((new DateTime(2025, 2, 1), 1234.56m, "USD", "corregit"), (updated.Date, updated.Amount, updated.Currency, updated.Note));
        BalanceCheckpoint stored = Assert.Single(this._balances.GetAll());
        Assert.Equal(1234.56m, stored.Amount);
        Assert.Equal(this._abn.Id, stored.AccountId);
    }

    [Fact]
    public void UpdateCheckpoint_IsNull_WhenItDoesNotExist()
    {
        Assert.Null(this.Service.UpdateCheckpoint(Guid.NewGuid(), Request(new DateTime(2025, 1, 31), 1m)));
    }

    [Fact]
    public void UpdateCheckpoint_Throws_ForACheckpointReadFromAFile_AndChangesNothing()
    {
        BalanceCheckpoint fromFile = new(Guid.NewGuid(), this._abn.Id, new DateTime(2025, 1, 31), 5m, "EUR", BalanceOrigin.Csv, "ABN_2025.csv");
        this.Store(fromFile);

        Assert.Throws<ArgumentException>(() => this.Service.UpdateCheckpoint(fromFile.Id, Request(new DateTime(2025, 1, 31), 99m)));

        Assert.Equal(5m, Assert.Single(this._balances.GetAll()).Amount);
    }

    [Fact]
    public void UpdateCheckpoint_Throws_WhenItMovesOntoTheDayOfAnotherManualCheckpoint_AndChangesNothing()
    {
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 31), 1000m));
        Guid second = this.Created(this._abn.Id, Request(new DateTime(2025, 2, 28), 1100m)).Id;

        Assert.Throws<ArgumentException>(() => this.Service.UpdateCheckpoint(second, Request(new DateTime(2025, 1, 31), 1100m)));

        Assert.Equal(new DateTime(2025, 2, 28), this._balances.GetAll().Single(c => c.Id == second).Date);
    }

    [Fact]
    public void DeleteCheckpoint_RemovesIt_AndSaysWhenItDoesNotExist()
    {
        Guid id = this.Created(this._abn.Id, Request(new DateTime(2025, 1, 31), 1000m)).Id;

        Assert.False(this.Service.DeleteCheckpoint(Guid.NewGuid()));
        Assert.True(this.Service.DeleteCheckpoint(id));

        Assert.Empty(this._balances.GetAll());
    }

    [Fact]
    public void GetMismatchWarnings_HasOneBalanceMismatchPerCheckpointThatDoesNotMatch()
    {
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 2, 1), 100m, TransactionCategory.EXPENSE));
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 2, 10), 250.50m, TransactionCategory.INCOME));
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 2, 28), 60.25m, TransactionCategory.EXPENSE));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 31), 1000.00m));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 2, 28), 1100.00m));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 3, 31), 1090.25m));

        IReadOnlyList<ValidationError> warnings = this.Service.GetMismatchWarnings();

        // 02-28: real 1100.00 against calculated 1090.25 (difference 9.75); 03-31: real 1090.25 against 1090.25 matches.
        ValidationError warning = Assert.Single(warnings);
        Assert.Equal("BALANCE_MISMATCH", warning.Field);
        Assert.Equal("warning", warning.Severity);
        Assert.Equal("BalanceCheckpoint", warning.EntityType);
        Assert.Equal(new DateOnly(2025, 2, 28), warning.Date);
        Assert.Equal(this._balances.GetAll().Single(c => c.Date == new DateTime(2025, 2, 28)).Id, Assert.Single(warning.EntityIds!));
        Assert.Contains("ABN AMRO corrent", warning.Message);
        Assert.Contains("(EUR)", warning.Message);
        Assert.Contains("2025-02-28", warning.Message);
        Assert.Contains("real balance 1100.00", warning.Message);
        Assert.Contains("calculated 1090.25", warning.Message);
        Assert.Contains("difference 9.75", warning.Message);
    }

    [Fact]
    public void GetMismatchWarnings_IsEmpty_WhenEverythingMatches_OrThereAreNoCheckpoints()
    {
        Assert.Empty(this.Service.GetMismatchWarnings());

        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 2, 1), 100m, TransactionCategory.EXPENSE));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 31), 1000.00m));
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 2, 1), 900.005m));

        Assert.Empty(this.Service.GetMismatchWarnings());
    }

    private string WriteDegiro(string name)
    {
        string path = Path.Combine(this._directory, name);
        string[] lines =
        {
            DegiroHeader,
            "03-02-2025,10:15,03-02-2025,,,Ingreso,,EUR,\"100,00\",EUR,\"1.234,56\",",
            "03-02-2025,09:00,03-02-2025,FICT CORP,US0000000001,Dividendo,,USD,\"5,00\",USD,\"210,50\",",
            "02-02-2025,15:30,02-02-2025,,,Comisión,,EUR,\"-1,00\",EUR,\"1.134,56\",",
        };
        File.WriteAllLines(path, lines);
        return path;
    }

    private string WriteIbkr(string name)
    {
        string path = Path.Combine(this._directory, name);
        string[] lines =
        {
            "Statement,Header,Field Name,Field Value\n",
            "Statement,Data,Period,\"January 1, 2024 - December 31, 2024\"\n",
            "Cash Report,Header,Currency Summary,Currency,Total,Securities\n",
            "Cash Report,Data,Ending Cash,EUR,100.00,100.00\n",
            "Cash Report,Data,Ending Cash,USD,50.00,50.00\n",
            "Cash Report,Data,Ending Cash,Base Currency Summary,145.00,145.00\n",
        };
        File.WriteAllText(path, string.Concat(lines));
        return path;
    }

    [Fact]
    public void CreateCheckpoint_KeepsTheCashOfABrokerageAccountInAnyCurrency()
    {
        BalanceCheckpointDto eur = this.Created(this._broker.Id, Request(new DateTime(2025, 1, 31), 120.5m, note: "Trade Republic"));
        BalanceCheckpointDto usd = this.Created(this._broker.Id, Request(new DateTime(2025, 1, 31), 30m, "USD"));

        Assert.Equal(("Manual", "EUR", 120.5m), (eur.Origin, eur.Currency, eur.Amount));
        Assert.Equal("USD", usd.Currency);
        Assert.Equal(2, this._balances.GetAll().Count);
    }

    [Fact]
    public void GetAccountBalance_OfABrokerageAccount_HasTheRealBalanceOnly_NoCalculatedBalanceNorDifference()
    {
        this._transactions.AddOrUpdate(Tx("Degiro_2025.csv", new DateTime(2025, 2, 1), 100m, TransactionCategory.EXPENSE));
        this.Created(this._broker.Id, Request(new DateTime(2025, 1, 31), 1000m));
        this.Created(this._broker.Id, Request(new DateTime(2025, 2, 28), 5m));

        AccountBalanceDto balance = this.BalanceOf(this._broker.Id, new DateTime(2025, 3, 1));

        CurrencyBalanceDto eur = Assert.Single(balance.Balances);
        Assert.Equal((5m, null), (eur.RealAmount, eur.CalculatedAmount));
        Assert.All(balance.Checkpoints, c => Assert.Equal((null, null, null), (c.CalculatedAmount, c.Difference, c.Matches)));
        Assert.Equal(new[] { 1000m, 5m }, balance.Checkpoints.Select(c => c.Amount));
        Assert.Empty(this.Service.GetMismatchWarnings());
    }

    [Fact]
    public async Task ImportFileAsync_StoresTheLastDegiroBalanceOfEachDayAndCurrency_ForABrokerageAccount()
    {
        string file = this.WriteDegiro("Degiro_2025.csv");

        BalanceImportDto result = await this.Imported(file, "Degiro_2025.csv", dryRun: false);

        Assert.Equal(("Ready", "Degiro", 3, 3, 0), (result.Status, result.AccountName, result.Readings, result.New, result.Existing));
        Assert.Equal(new DateTime(2025, 2, 2), result.FirstDate);
        Assert.Equal(new DateTime(2025, 2, 3), result.LastDate);
        Assert.Equal(
            new (string, DateTime, decimal)[] { ("EUR", new DateTime(2025, 2, 2), 1134.56m), ("EUR", new DateTime(2025, 2, 3), 1234.56m), ("USD", new DateTime(2025, 2, 3), 210.50m) },
            this._balances.GetAll().OrderBy(c => c.Currency, StringComparer.Ordinal).ThenBy(c => c.Date).Select(c => (c.Currency, c.Date, c.Amount)));
        Assert.All(this._balances.GetAll(), c => Assert.Equal((this._broker.Id, BalanceOrigin.Csv, "Degiro_2025.csv"), (c.AccountId, c.Origin, c.SourceRef)));
        Assert.Empty(this._transactions.GetAll());
    }

    [Fact]
    public async Task ImportFileAsync_OfTheSameBrokerFileTwice_DoesNotDuplicateAnything()
    {
        string degiro = this.WriteDegiro("Degiro_2025.csv");
        await this.Imported(degiro, "Degiro_2025.csv", dryRun: false);

        BalanceImportDto preview = await this.Imported(degiro, "Degiro_2025.csv", dryRun: true);
        BalanceImportDto again = await this.Imported(degiro, "Degiro_2025.csv", dryRun: false);

        Assert.Equal((0, 3), (preview.New, preview.Existing));
        Assert.Equal((0, 3), (again.New, again.Existing));
        Assert.Equal(3, this._balances.GetAll().Count);
    }

    [Fact]
    public async Task ImportFileAsync_StoresTheIbkrEndingCashPerCurrencyAtTheEndOfThePeriod_AndDoesNotDuplicateIt()
    {
        this._accounts.Modify(book =>
        {
            book.Rules.Add(new SourceRule(Guid.NewGuid(), "U8997440_*.csv", this._broker.Id));
            return true;
        });
        string file = this.WriteIbkr("U8997440_2024_2024.csv");

        BalanceImportDto first = await this.Imported(file, "U8997440_2024_2024.csv", dryRun: false);
        BalanceImportDto second = await this.Imported(file, "U8997440_2024_2024.csv", dryRun: false);

        Assert.Equal(("Ready", 2, 0), (first.Status, first.New, second.New));
        Assert.Equal(
            new (string, DateTime, decimal)[] { ("EUR", new DateTime(2024, 12, 31), 100m), ("USD", new DateTime(2024, 12, 31), 50m) },
            this._balances.GetAll().OrderBy(c => c.Currency, StringComparer.Ordinal).Select(c => (c.Currency, c.Date, c.Amount)));
    }

    [Fact]
    public async Task ImportFileAsync_OfABrokerFile_DoesNotTouchAManualBalanceOfTheSameDay()
    {
        this.Created(this._broker.Id, Request(new DateTime(2025, 2, 3), 77m));

        BalanceImportDto result = await this.Imported(this.WriteDegiro("Degiro_2025.csv"), "Degiro_2025.csv", dryRun: false);

        Assert.Equal(3, result.New);
        Assert.Equal(4, this._balances.GetAll().Count);
        Assert.Equal(1, this._balances.GetAll().Count(c => c.Origin == BalanceOrigin.Manual));
    }

    [Fact]
    public void GetMismatchWarnings_ReportsTheAccountsOfEachCurrencySeparately_AndSkipsAccountsThatAreNotCash()
    {
        this.Store(new BalanceCheckpoint(Guid.NewGuid(), this._revolut.Id, new DateTime(2025, 2, 1), 100m, "EUR", BalanceOrigin.Csv, "Account (1).csv"));
        this.Store(new BalanceCheckpoint(Guid.NewGuid(), this._revolut.Id, new DateTime(2025, 2, 2), 50m, "USD", BalanceOrigin.Csv, "Account (1).csv"));
        this.Store(new BalanceCheckpoint(Guid.NewGuid(), this._revolut.Id, new DateTime(2025, 2, 9), 80m, "USD", BalanceOrigin.Csv, "Account (1).csv"));
        this.Store(new BalanceCheckpoint(Guid.NewGuid(), this._broker.Id, new DateTime(2025, 2, 1), 1m, "EUR", BalanceOrigin.Csv, "Degiro_1.csv"));
        this.Store(new BalanceCheckpoint(Guid.NewGuid(), this._broker.Id, new DateTime(2025, 2, 9), 999m, "EUR", BalanceOrigin.Csv, "Degiro_1.csv"));
        this._transactions.AddOrUpdate(Tx("Account (1).csv", new DateTime(2025, 2, 5), 20m, TransactionCategory.EXPENSE, "USD"));

        ValidationError warning = Assert.Single(this.Service.GetMismatchWarnings());

        // USD: 50 - 20 = 30 calculated against 80 real. The EUR checkpoint is its own anchor, the broker is not cash.
        Assert.Contains("'Revolut' (USD)", warning.Message);
        Assert.Contains("real balance 80.00, calculated 30.00, difference 50.00", warning.Message);
    }

    [Fact]
    public async Task ImportFileAsync_StoresOneCsvCheckpointPerDay_AndNeverTouchesTransactions()
    {
        string file = this.WriteAbn(
            "ABN_2025.csv",
            "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop",
            "NL00FICT0123456789,EUR,20250102,20250102,950.00,1450.00,500.00,Salary",
            "NL00FICT0123456789,EUR,20250103,20250103,1450.00,1400.50,-49.50,Bakery");

        BalanceImportDto result = await this.Imported(file, "ABN_2025.csv", dryRun: false);

        Assert.Equal(("ABN_2025.csv", "Ready", "ABN AMRO corrent", 2, 2, 0), (result.File, result.Status, result.AccountName, result.Readings, result.New, result.Existing));
        Assert.Equal((new DateTime(2025, 1, 2), new DateTime(2025, 1, 3)), (result.FirstDate, result.LastDate));
        List<BalanceCheckpoint> stored = this._balances.GetAll().OrderBy(c => c.Date).ToList();
        Assert.Equal(new[] { 1450.00m, 1400.50m }, stored.Select(c => c.Amount));
        Assert.All(stored, c =>
        {
            Assert.Equal(this._abn.Id, c.AccountId);
            Assert.Equal(BalanceOrigin.Csv, c.Origin);
            Assert.Equal("ABN_2025.csv", c.SourceRef);
            Assert.Equal("EUR", c.Currency);
        });
        Assert.Empty(this._transactions.GetAll());
    }

    [Fact]
    public async Task ImportFileAsync_RepeatedAddsNoCheckpoint()
    {
        string file = this.WriteAbn(
            "ABN_2025.csv",
            "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop",
            "NL00FICT0123456789,EUR,20250103,20250103,950.00,900.00,-50.00,Bakery");
        await this.Service.ImportFileAsync(file, "ABN_2025.csv", dryRun: false);

        BalanceImportDto again = await this.Imported(file, "ABN_2025.csv", dryRun: false);

        Assert.Equal((2, 0, 2), (again.Readings, again.New, again.Existing));
        Assert.Equal(2, this._balances.GetAll().Count);
    }

    [Fact]
    public async Task ImportFileAsync_AFileWithAnotherNameThatOverlaps_OnlyAddsTheDaysNotStoredYet()
    {
        string first = this.WriteAbn(
            "ABN_2025.csv",
            "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop",
            "NL00FICT0123456789,EUR,20250103,20250103,950.00,900.00,-50.00,Bakery");
        string second = this.WriteAbn(
            "ABN_2025_b.csv",
            "NL00FICT0123456789,EUR,20250103,20250103,950.00,900.00,-50.00,Bakery",
            "NL00FICT0123456789,EUR,20250104,20250104,900.00,880.00,-20.00,Tram");
        await this.Service.ImportFileAsync(first, "ABN_2025.csv", dryRun: false);

        BalanceImportDto result = await this.Imported(second, "ABN_2025_b.csv", dryRun: false);

        Assert.Equal((2, 1, 1), (result.Readings, result.New, result.Existing));
        Assert.Equal(3, this._balances.GetAll().Count);
    }

    [Fact]
    public async Task ImportFileAsync_AManualCheckpointOnTheSameDayDoesNotCountAsStored()
    {
        this.Service.CreateCheckpoint(this._abn.Id, Request(new DateTime(2025, 1, 2), 1450.00m));
        string file = this.WriteAbn("ABN_2025.csv", "NL00FICT0123456789,EUR,20250102,20250102,1000.00,1450.00,450.00,Salary");

        BalanceImportDto result = await this.Imported(file, "ABN_2025.csv", dryRun: false);

        Assert.Equal(1, result.New);
        Assert.Equal(2, this._balances.GetAll().Count);
    }

    [Fact]
    public async Task ImportFileAsync_DryRunSaysWhatWouldBeStored_AndStoresNothing()
    {
        string file = this.WriteAbn(
            "ABN_2025.csv",
            "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop",
            "NL00FICT0123456789,EUR,20250103,20250103,950.00,900.00,-50.00,Bakery");

        BalanceImportDto preview = await this.Imported(file, "ABN_2025.csv", dryRun: true);

        Assert.Equal(("Ready", 2, 2, 0), (preview.Status, preview.Readings, preview.New, preview.Existing));
        Assert.Empty(this._balances.GetAll());

        await this.Service.ImportFileAsync(file, "ABN_2025.csv", dryRun: false);
        BalanceImportDto previewAgain = await this.Imported(file, "ABN_2025.csv", dryRun: true);

        Assert.Equal((0, 2), (previewAgain.New, previewAgain.Existing));
    }

    [Fact]
    public async Task ImportFileAsync_StoresNothing_WhenNoRuleCoversTheFile()
    {
        string file = this.WriteAbn("ABN_other.csv", "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop");

        BalanceImportDto result = await this.Imported(file, "no-rule-covers-this.csv", dryRun: false);

        Assert.Equal(("NoAccount", null, 1, 0), (result.Status, result.AccountName, result.Readings, result.New));
        Assert.Empty(this._balances.GetAll());
    }

    [Fact]
    public async Task ImportFileAsync_StoresNothing_WhenTheAccountOfTheFileIsNeitherCashNorBrokerage()
    {
        Account funds = this.AddAccount(AccountKind.Funds);
        this._accounts.Modify(book =>
        {
            book.Rules.Add(new SourceRule(Guid.NewGuid(), "Fund_*.csv", funds.Id));
            return true;
        });
        string file = this.WriteAbn("ABN_x.csv", "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop");

        BalanceImportDto result = await this.Imported(file, "Fund_2025.csv", dryRun: false);

        Assert.Equal(("NotCash", "Funds", 0), (result.Status, result.AccountName, result.New));
        Assert.Empty(this._balances.GetAll());
    }

    [Fact]
    public async Task ImportFileAsync_SaysThereAreNoBalances_WhenTheFileHasNone()
    {
        string file = this.WriteAbn("ABN_2022.csv", "NL00FICT0123456789,EUR,20220102,20220102,NaN,NaN,-50.00,Shop");

        BalanceImportDto result = await this.Imported(file, "ABN_2022.csv", dryRun: false);

        Assert.Equal(("NoBalances", "ABN AMRO corrent", 0), (result.Status, result.AccountName, result.Readings));
    }

    [Fact]
    public async Task ImportFileAsync_IsNull_ForAFileThatCarriesNoBalance()
    {
        string path = Path.Combine(this._directory, "ABN_notes.txt");
        File.WriteAllText(path, "Fecha,Hora,Producto\n1,2,3");

        // The name says ABN, so it is read as one: a different file is the one that is null.
        string other = Path.Combine(this._directory, "other.csv");
        File.WriteAllText(other, "Fecha,Hora,Producto\n1,2,3");

        Assert.Null(await this.Service.ImportFileAsync(other, "other.csv", dryRun: false));
    }

    [Fact]
    public async Task CalculatedBalance_MatchesTheReal_ForAnAbnFileWithAnIncomingAndAnOutgoingTransfer()
    {
        // The direction of a transfer comes from the sign in the file: -300 to Revolut leaves, +200 from Revolut arrives.
        // 950.00 (end of 01-02) - 300 + 200 = 850.00, the balance the bank reports at the end of 01-03.
        string file = this.WriteAbn(
            "ABN_2025.csv",
            "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop",
            "NL00FICT0123456789,EUR,20250103,20250103,950.00,650.00,-300.00,\"/TRTP/SEPA OVERBOEKING/IBAN/NL00ABNA0000000000/BIC/ABNANL2A/NAME/Revolut/EREF/OUT\"",
            "NL00FICT0123456789,EUR,20250103,20250103,650.00,850.00,200.00,\"/TRTP/SEPA OVERBOEKING/IBAN/NL00ABNA0000000000/BIC/ABNANL2A/NAME/Revolut/EREF/IN\"");
        (IEnumerable<Transaction> parsed, _, _) = await new AbnAmroImportService().ParseAllAsync(file);
        List<Transaction> transactions = parsed.ToList();
        foreach (Transaction transaction in transactions)
        {
            transaction.SetSource("ABN_2025.csv");
            this._transactions.AddOrUpdate(transaction);
        }

        await this.Imported(file, "ABN_2025.csv", dryRun: false);

        Assert.Equal(
            new[] { TransactionCategory.EXPENSE, TransactionCategory.TRANSFER, TransactionCategory.DEPOSIT },
            transactions.Select(t => t.Category));
        List<BalanceCheckpointDto> checkpoints = this.BalanceOf(this._abn.Id, new DateTime(2025, 1, 31)).Checkpoints;
        Assert.Equal(new[] { 950.00m, 850.00m }, checkpoints.Select(c => c.Amount));
        Assert.Equal(new decimal?[] { 950.00m, 850.00m }, checkpoints.Select(c => c.CalculatedAmount));
        Assert.All(checkpoints, c => Assert.True(c.Matches));
        Assert.Empty(this.Service.GetMismatchWarnings());
    }

    [Fact]
    public async Task CalculatedBalance_MatchesTheReal_ForARevolutFileWithAnIncomingAndAnOutgoingTransfer()
    {
        string path = Path.Combine(this._directory, "Account (1).csv");
        string[] lines =
        {
            "Type,Product,Started Date,Completed Date,Description,Amount,Fee,Currency,State,Balance",
            "DEPOSIT,Current,2025-03-10 08:00:00,2025-03-10 08:01:00,Top up,100.00,0.00,EUR,COMPLETED,100.00",
            "TRANSFER,Current,2025-03-11 08:00:00,2025-03-11 08:01:00,To Francesc,-30.00,0.00,EUR,COMPLETED,70.00",
            "TRANSFER,Current,2025-03-11 09:00:00,2025-03-11 09:01:00,From Francesc,10.00,0.00,EUR,COMPLETED,80.00",
        };
        File.WriteAllLines(path, lines);
        (IEnumerable<Transaction> parsed, _, _) = await new RevolutImportService().ParseAllAsync(path);
        foreach (Transaction transaction in parsed)
        {
            transaction.SetSource("Account (1).csv");
            this._transactions.AddOrUpdate(transaction);
        }

        await this.Imported(path, "Account (1).csv", dryRun: false);

        List<BalanceCheckpointDto> checkpoints = this.BalanceOf(this._revolut.Id, new DateTime(2025, 3, 31)).Checkpoints;
        Assert.Equal(new[] { 100.00m, 80.00m }, checkpoints.Select(c => c.Amount));
        Assert.All(checkpoints, c => Assert.True(c.Matches));
    }

    [Fact]
    public async Task ImportFileAsync_ARevolutFileGivesOneCheckpointPerCurrency()
    {
        string path = Path.Combine(this._directory, "Account (1).csv");
        string[] lines =
        {
            "Type,Product,Started Date,Completed Date,Description,Amount,Fee,Currency,State,Balance",
            "CARD_PAYMENT,Current,2025-03-10 08:00:00,2025-03-10 08:01:00,Coffee,-3.50,0.00,EUR,COMPLETED,96.50",
            "CARD_PAYMENT,Current,2025-03-10 14:00:00,2025-03-10 14:01:00,Taxi,-20.00,0.00,USD,COMPLETED,180.00",
        };
        File.WriteAllLines(path, lines);

        BalanceImportDto result = await this.Imported(path, "Account (1).csv", dryRun: false);

        Assert.Equal(("Ready", "Revolut", 2, 2), (result.Status, result.AccountName, result.Readings, result.New));
        Assert.Equal(new[] { "EUR", "USD" }, this._balances.GetAll().Select(c => c.Currency).OrderBy(c => c));
        Assert.All(this._balances.GetAll(), c => Assert.Equal(this._revolut.Id, c.AccountId));
    }
}
