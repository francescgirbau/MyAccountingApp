using MyAccountingApp.Core.Imports.Common;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Core.Tests.Services;

public sealed class BalanceCsvReaderTests : IDisposable
{
    private const string AbnHeader = "accountNumber,mutationcode,transactiondate,valuedate,startsaldo,endsaldo,amount,description";
    private const string DegiroHeader = "Fecha,Hora,Fecha valor,Producto,ISIN,Descripción,Tipo,Variación,,Saldo,,ID Orden";
    private const string RevolutHeader = "Type,Product,Started Date,Completed Date,Description,Amount,Fee,Currency,State,Balance";
    private const string IbkrAnnual =
        "Statement,Header,Field Name,Field Value\n" +
        "Statement,Data,BrokerName,Interactive Brokers Ireland Limited\n" +
        "Statement,Data,Period,\"January 1, 2024 - December 31, 2024\"\n" +
        "Cash Report,Header,Currency Summary,Currency,Total,Securities,Futures\n" +
        "Cash Report,Data,Starting Cash,EUR,100.50,100.50,0\n" +
        "Cash Report,Data,Starting Cash,USD,10.00,10.00,0\n" +
        "Cash Report,Data,Ending Cash,EUR,\"1,234.50\",\"1,234.50\",0\n" +
        "Cash Report,Data,Ending Cash,USD,250.25,250.25,0\n" +
        "Cash Report,Data,Ending Settled Cash,USD,999.99,999.99,0\n" +
        "Cash Report,Data,Ending Cash,Base Currency Summary,1500.00,1500.00,0\n" +
        "Cash Report,Data,Base Currency Summary,Ending Cash,1500.00,1500.00,0\n";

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
    public async Task ReadAsync_Degiro_TakesTheLastBalanceOfEachDayAndCurrency_FromAFileThatIsNewestFirst()
    {
        string file = this.Write(
            "Account.csv",
            DegiroHeader,
            "03-02-2025,10:15,03-02-2025,,,Ingreso,,EUR,\"100,00\",EUR,\"1.234,56\",",
            "03-02-2025,09:00,03-02-2025,FICT CORP,US0000000001,Dividendo,,USD,\"5,00\",USD,\"210,50\",",
            "02-02-2025,15:30,02-02-2025,,,Comisión,,EUR,\"-1,00\",EUR,\"1.134,56\",",
            "02-02-2025,09:00,02-02-2025,,,Ingreso,,EUR,\"1.000,00\",EUR,\"1.135,56\",",
            "02-02-2025,08:00,02-02-2025,FICT CORP,US0000000001,Dividendo,,USD,\"205,50\",USD,\"205,50\",");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.Equal(
            new[]
            {
                new BalanceReading(new DateTime(2025, 2, 2), "EUR", 1134.56m),
                new BalanceReading(new DateTime(2025, 2, 2), "USD", 205.50m),
                new BalanceReading(new DateTime(2025, 2, 3), "EUR", 1234.56m),
                new BalanceReading(new DateTime(2025, 2, 3), "USD", 210.50m),
            },
            readings);
    }

    [Fact]
    public async Task ReadAsync_Degiro_GivesTheSameBalances_WhateverTheOrderOfTheFile()
    {
        string newestFirst = this.Write(
            "Account_a.csv",
            DegiroHeader,
            "03-02-2025,10:15,03-02-2025,,,Ingreso,,EUR,\"100,00\",EUR,\"300,00\",",
            "02-02-2025,15:30,02-02-2025,,,Comisión,,EUR,\"-1,00\",EUR,\"200,00\",");
        string oldestFirst = this.Write(
            "Account_b.csv",
            DegiroHeader,
            "02-02-2025,15:30,02-02-2025,,,Comisión,,EUR,\"-1,00\",EUR,\"200,00\",",
            "03-02-2025,10:15,03-02-2025,,,Ingreso,,EUR,\"100,00\",EUR,\"300,00\",");

        IReadOnlyList<BalanceReading>? fromNewest = await this._reader.ReadAsync(newestFirst);
        IReadOnlyList<BalanceReading>? fromOldest = await this._reader.ReadAsync(oldestFirst);

        Assert.Equal(fromNewest, fromOldest);
        Assert.Equal(new[] { 200.00m, 300.00m }, fromNewest!.Select(r => r.Amount));
    }

    [Fact]
    public async Task ReadAsync_Degiro_OnTheSameMinuteTheLaterRowOfTheEventsWins()
    {
        // Newest first: the row above happened after the one below, even on the same minute.
        string file = this.Write(
            "Account.csv",
            DegiroHeader,
            "04-02-2025,09:00,04-02-2025,FICT CORP,US0000000001,Comisión,,EUR,\"-2,00\",EUR,\"50,00\",",
            "04-02-2025,09:00,04-02-2025,FICT CORP,US0000000001,Dividendo,,EUR,\"10,00\",EUR,\"52,00\",");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.Equal(new BalanceReading(new DateTime(2025, 2, 4), "EUR", 50.00m), Assert.Single(readings!));
    }

    [Fact]
    public async Task ReadAsync_Degiro_IgnoresRowsWithoutABalance()
    {
        string file = this.Write(
            "Account.csv",
            DegiroHeader,
            "05-02-2025,09:00,05-02-2025,,,Nota,,,,,,",
            "04-02-2025,09:00,04-02-2025,,,Ingreso,,EUR,\"10,00\",EUR,\"10,00\",");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.Equal(new BalanceReading(new DateTime(2025, 2, 4), "EUR", 10.00m), Assert.Single(readings!));
    }

    [Fact]
    public async Task ReadAsync_Ibkr_TakesTheEndingCashOfEachCurrencyAtTheEndOfThePeriod()
    {
        string file = this.WriteRaw("U8997440_2024_2024.csv", IbkrAnnual);

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.Equal(
            new[]
            {
                new BalanceReading(new DateTime(2024, 12, 31), "EUR", 1234.50m),
                new BalanceReading(new DateTime(2024, 12, 31), "USD", 250.25m),
            },
            readings);
    }

    [Fact]
    public async Task ReadAsync_Ibkr_IsRecognisedByItsContent_WhateverTheNameOfTheFile()
    {
        string file = this.WriteRaw("statement.csv", IbkrAnnual);

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.Equal(2, readings!.Count);
    }

    [Fact]
    public async Task ReadAsync_Ibkr_DatesThePartialPeriodAtItsEnd_AndASingleDayAtThatDay()
    {
        string partial = this.WriteRaw(
            "U8997440_2025_2025.csv",
            IbkrAnnual.Replace("January 1, 2024 - December 31, 2024", "January 1, 2025 - September 30, 2025"));
        string singleDay = this.WriteRaw(
            "U8997440_day.csv",
            IbkrAnnual.Replace("January 1, 2024 - December 31, 2024", "March 5, 2025"));

        IReadOnlyList<BalanceReading>? partialReadings = await this._reader.ReadAsync(partial);
        IReadOnlyList<BalanceReading>? singleDayReadings = await this._reader.ReadAsync(singleDay);

        Assert.All(partialReadings!, r => Assert.Equal(new DateTime(2025, 9, 30), r.Date));
        Assert.All(singleDayReadings!, r => Assert.Equal(new DateTime(2025, 3, 5), r.Date));
    }

    [Fact]
    public async Task ReadAsync_Ibkr_ReturnsNothing_WhenThereIsNoPeriodOrNoCashReport()
    {
        string noPeriod = this.WriteRaw(
            "U8997440_a.csv",
            "Statement,Header,Field Name,Field Value\nCash Report,Header,Currency Summary,Currency,Total\nCash Report,Data,Ending Cash,EUR,10.00\n");
        string noCash = this.WriteRaw(
            "U8997440_b.csv",
            "Statement,Header,Field Name,Field Value\nStatement,Data,Period,\"January 1, 2024 - December 31, 2024\"\n");

        IReadOnlyList<BalanceReading>? withoutPeriod = await this._reader.ReadAsync(noPeriod);
        IReadOnlyList<BalanceReading>? withoutCash = await this._reader.ReadAsync(noCash);

        Assert.Empty(withoutPeriod!);
        Assert.Empty(withoutCash!);
    }

    [Fact]
    public async Task ReadAsync_ReturnsNull_ForAFileThatCarriesNoBalance()
    {
        string file = this.Write("selfbank_2025.csv", "Fecha Operación;Fecha Valor;Movimiento;Categoría;Importe", "01/01/2025;01/01/2025;X;Y;1,00");

        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(file);

        Assert.Null(readings);
    }

    private string WriteRaw(string name, string content)
    {
        string path = Path.Combine(this._directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    private string Write(string name, params string[] lines)
    {
        string path = Path.Combine(this._directory, name);
        File.WriteAllLines(path, lines);
        return path;
    }
}
