using MyAccountingApp.Core.Imports.Common;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Core.Tests.Services;

public sealed class BalanceCsvReaderTests : IDisposable
{
    private const string AbnHeader = "accountNumber,mutationcode,transactiondate,valuedate,startsaldo,endsaldo,amount,description";
    private const string RevolutHeader = "Type,Product,Started Date,Completed Date,Description,Amount,Fee,Currency,State,Balance";

    private readonly string _directory = Directory.CreateTempSubdirectory("balance-reader-").FullName;
    private readonly BalanceCsvReader _reader = new();

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task ReadAsync_Abn_TakesTheEndBalanceOfTheLastRowOfEachDay()
    {
        string file = this.Write(
            "ABN_2025.csv",
            AbnHeader,
            "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,\"BEA, Shop\"",
            "NL00FICT0123456789,EUR,20250102,20250102,950.00,1450.00,500.00,SEPA Salary",
            "NL00FICT0123456789,EUR,20250103,20250103,1450.00,1400.50,-49.50,\"BEA, Bakery\"");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.NotNull(readings);
        Assert.Equal(
            new[]
            {
                new BalanceReading(new DateTime(2025, 1, 2), "EUR", 1450.00m),
                new BalanceReading(new DateTime(2025, 1, 3), "EUR", 1400.50m),
            },
            readings);
    }

    [Fact]
    public async Task ReadAsync_Abn_IgnoresRowsWithoutABalance()
    {
        string file = this.Write(
            "ABN_2023.csv",
            AbnHeader,
            "NL00FICT0123456789,EUR,20230102,20230102,NaN,NaN,-10.00,Old row",
            "NL00FICT0123456789,EUR,20230103,20230103,100.00,90.00,-10.00,Row with balance",
            "NL00FICT0123456789,EUR,20230104,20230104,NaN,NaN,-5.00,Another old row");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        BalanceReading reading = Assert.Single(readings!);
        Assert.Equal(new BalanceReading(new DateTime(2023, 1, 3), "EUR", 90.00m), reading);
    }

    [Fact]
    public async Task ReadAsync_Abn_ReturnsNothing_WhenNoRowHasABalance()
    {
        string file = this.Write(
            "ABN_2022.csv",
            AbnHeader,
            "NL00FICT0123456789,EUR,20220102,20220102,NaN,NaN,-10.00,Old row");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.NotNull(readings);
        Assert.Empty(readings);
    }

    [Fact]
    public async Task ReadAsync_Abn_IsDetectedByTheHeader_WhenTheNameDoesNotSayIt()
    {
        string file = this.Write(
            "export.csv",
            AbnHeader,
            "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.Equal(950.00m, Assert.Single(readings!).Amount);
    }

    [Fact]
    public async Task ReadAsync_Revolut_KeepsOneBalancePerDayAndCurrency_FromCompletedRowsOnly()
    {
        string file = this.Write(
            "Account (1).csv",
            RevolutHeader,
            "CARD_PAYMENT,Current,2025-03-10 08:00:00,2025-03-10 08:01:00,Coffee,-3.50,0.00,EUR,COMPLETED,96.50",
            "CARD_PAYMENT,Current,2025-03-10 12:00:00,2025-03-10 12:01:00,Lunch,-10.00,0.00,EUR,COMPLETED,86.50",
            "CARD_PAYMENT,Current,2025-03-10 13:00:00,2025-03-10 13:01:00,Cancelled,-99.00,0.00,EUR,REVERTED,0.01",
            "CARD_PAYMENT,Current,2025-03-10 14:00:00,2025-03-10 14:01:00,Taxi,-20.00,0.00,USD,COMPLETED,180.00",
            "TOPUP,Current,2025-03-11 09:00:00,2025-03-11 09:01:00,Top up,50.00,0.00,EUR,COMPLETED,136.50");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.Equal(
            new[]
            {
                new BalanceReading(new DateTime(2025, 3, 10), "EUR", 86.50m),
                new BalanceReading(new DateTime(2025, 3, 10), "USD", 180.00m),
                new BalanceReading(new DateTime(2025, 3, 11), "EUR", 136.50m),
            },
            readings);
    }

    [Fact]
    public async Task ReadAsync_Revolut_SkipsRowsWithAnEmptyBalance()
    {
        string file = this.Write(
            "Account (2).csv",
            RevolutHeader,
            "TRANSFER,Current,2025-03-10 08:00:00,2025-03-10 08:01:00,To pocket,-5.00,0.00,EUR,COMPLETED,",
            "TRANSFER,Current,2025-03-11 08:00:00,2025-03-11 08:01:00,From pocket,5.00,0.00,EUR,COMPLETED,25.00");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.Equal(new BalanceReading(new DateTime(2025, 3, 11), "EUR", 25.00m), Assert.Single(readings!));
    }

    [Fact]
    public async Task ReadAsync_ReturnsNull_ForAFileThatCarriesNoBalance()
    {
        string file = this.Write("selfbank_2025.csv", "Fecha Operación;Fecha Valor;Movimiento;Categoría;Importe", "01/01/2025;01/01/2025;X;Y;1,00");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.Null(readings);
    }

    private string Write(string name, params string[] lines)
    {
        string path = Path.Combine(this._directory, name);
        File.WriteAllLines(path, lines);
        return path;
    }
}
