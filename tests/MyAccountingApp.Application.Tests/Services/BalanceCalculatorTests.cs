using MyAccountingApp.Application.Services;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Application.Tests.Services;

public class BalanceCalculatorTests
{
    private static readonly Guid AccountId = Guid.Parse("70000000-0000-0000-0000-000000000001");

    private static BalanceCheckpoint Checkpoint(DateTime date, decimal amount, string currency = "EUR", BalanceOrigin origin = BalanceOrigin.Manual) =>
        new(Guid.NewGuid(), AccountId, date, amount, currency, origin);

    private static CashMovement Move(DateTime date, decimal delta, string currency = "EUR") => new(date, currency, delta);

    /// <summary>
    /// Anchor: 1000.00 EUR at the end of 2025-01-31. Movements by hand:
    /// before the anchor +500 (already inside the 1000), on the anchor day -40 (also inside it),
    /// then -100 on 02-01, +250.50 on 02-10 and -60.25 on 02-28.
    /// </summary>
    private static (List<BalanceCheckpoint> Checkpoints, List<CashMovement> Movements) Scenario()
    {
        List<BalanceCheckpoint> checkpoints = new() { Checkpoint(new DateTime(2025, 1, 31), 1000.00m) };
        List<CashMovement> movements = new()
        {
            Move(new DateTime(2025, 1, 15), 500m),
            Move(new DateTime(2025, 1, 31), -40m),
            Move(new DateTime(2025, 2, 1), -100m),
            Move(new DateTime(2025, 2, 10), 250.50m),
            Move(new DateTime(2025, 2, 28), -60.25m),
            Move(new DateTime(2025, 2, 5), 10m, "USD"),
        };
        return (checkpoints, movements);
    }

    [Fact]
    public void Calculated_IsTheAnchorWhenNothingHappenedAfterIt()
    {
        (List<BalanceCheckpoint> checkpoints, List<CashMovement> movements) = Scenario();

        Assert.Equal(1000.00m, BalanceCalculator.Calculated(checkpoints, movements, "EUR", new DateTime(2025, 1, 31)));
    }

    [Fact]
    public void Calculated_AddsOnlyTheMovementsAfterTheAnchorUpToTheDay()
    {
        (List<BalanceCheckpoint> checkpoints, List<CashMovement> movements) = Scenario();

        Assert.Equal(900.00m, BalanceCalculator.Calculated(checkpoints, movements, "EUR", new DateTime(2025, 2, 9)));
        Assert.Equal(1150.50m, BalanceCalculator.Calculated(checkpoints, movements, "EUR", new DateTime(2025, 2, 10)));
        Assert.Equal(1090.25m, BalanceCalculator.Calculated(checkpoints, movements, "EUR", new DateTime(2025, 2, 28)));
        Assert.Equal(1090.25m, BalanceCalculator.Calculated(checkpoints, movements, "EUR", new DateTime(2026, 1, 1)));
    }

    [Fact]
    public void Calculated_IgnoresTheHourOfTheDay()
    {
        (List<BalanceCheckpoint> checkpoints, List<CashMovement> movements) = Scenario();

        Assert.Equal(900.00m, BalanceCalculator.Calculated(checkpoints, movements, "EUR", new DateTime(2025, 2, 9, 23, 59, 0)));
    }

    [Fact]
    public void Calculated_IsNull_WithoutAnAnchorInThatCurrency()
    {
        (List<BalanceCheckpoint> checkpoints, List<CashMovement> movements) = Scenario();

        Assert.Null(BalanceCalculator.Calculated(checkpoints, movements, "USD", new DateTime(2025, 2, 28)));
        Assert.Null(BalanceCalculator.Calculated(Array.Empty<BalanceCheckpoint>(), movements, "EUR", new DateTime(2025, 2, 28)));
    }

    [Fact]
    public void Calculated_IsNull_BeforeTheAnchor()
    {
        (List<BalanceCheckpoint> checkpoints, List<CashMovement> movements) = Scenario();

        Assert.Null(BalanceCalculator.Calculated(checkpoints, movements, "EUR", new DateTime(2025, 1, 30)));
    }

    [Fact]
    public void Calculated_KeepsEachCurrencyApart()
    {
        List<BalanceCheckpoint> checkpoints = new()
        {
            Checkpoint(new DateTime(2025, 1, 31), 1000m),
            Checkpoint(new DateTime(2025, 2, 3), 20m, "USD"),
        };
        List<CashMovement> movements = new()
        {
            Move(new DateTime(2025, 2, 5), 10m, "USD"),
            Move(new DateTime(2025, 2, 6), -30m),
            Move(new DateTime(2025, 2, 7), -2.5m, "USD"),
        };

        Assert.Equal(970m, BalanceCalculator.Calculated(checkpoints, movements, "EUR", new DateTime(2025, 2, 28)));
        Assert.Equal(27.5m, BalanceCalculator.Calculated(checkpoints, movements, "USD", new DateTime(2025, 2, 28)));
    }

    [Fact]
    public void Anchor_IsTheOldestCheckpointOfTheCurrency()
    {
        BalanceCheckpoint oldest = Checkpoint(new DateTime(2021, 1, 1), 5m);
        List<BalanceCheckpoint> checkpoints = new()
        {
            Checkpoint(new DateTime(2025, 1, 1), 1m),
            oldest,
            Checkpoint(new DateTime(2020, 1, 1), 9m, "USD"),
        };

        Assert.Same(oldest, BalanceCalculator.Anchor(checkpoints, "EUR"));
        Assert.Null(BalanceCalculator.Anchor(checkpoints, "CHF"));
    }

    [Fact]
    public void Real_IsTheLastCheckpointUpToTheDay()
    {
        BalanceCheckpoint january = Checkpoint(new DateTime(2025, 1, 31), 1000m);
        BalanceCheckpoint february = Checkpoint(new DateTime(2025, 2, 28), 1090.25m);
        BalanceCheckpoint march = Checkpoint(new DateTime(2025, 3, 31), 1200m);
        List<BalanceCheckpoint> checkpoints = new() { march, january, february };

        Assert.Null(BalanceCalculator.Real(checkpoints, "EUR", new DateTime(2025, 1, 30)));
        Assert.Same(january, BalanceCalculator.Real(checkpoints, "EUR", new DateTime(2025, 1, 31)));
        Assert.Same(january, BalanceCalculator.Real(checkpoints, "EUR", new DateTime(2025, 2, 27)));
        Assert.Same(february, BalanceCalculator.Real(checkpoints, "EUR", new DateTime(2025, 3, 30)));
        Assert.Same(march, BalanceCalculator.Real(checkpoints, "EUR", new DateTime(2030, 1, 1)));
        Assert.Null(BalanceCalculator.Real(checkpoints, "USD", new DateTime(2030, 1, 1)));
    }

    [Fact]
    public void OnTheSameDay_ThePrecedenceGoesToTheManualCheckpoint()
    {
        BalanceCheckpoint fromFile = Checkpoint(new DateTime(2025, 1, 31), 1000m, origin: BalanceOrigin.Csv);
        BalanceCheckpoint typed = Checkpoint(new DateTime(2025, 1, 31), 1001m, origin: BalanceOrigin.Manual);
        List<BalanceCheckpoint> checkpoints = new() { fromFile, typed };

        Assert.Same(typed, BalanceCalculator.Real(checkpoints, "EUR", new DateTime(2025, 1, 31)));
        Assert.Same(typed, BalanceCalculator.Anchor(checkpoints, "EUR"));
    }

    [Theory]
    [InlineData("0.00", true)]
    [InlineData("0.009", true)]
    [InlineData("-0.009", true)]
    [InlineData("0.01", false)]
    [InlineData("-0.01", false)]
    [InlineData("9.75", false)]
    public void IsWithinTolerance_MeansBelowOneCent(string difference, bool expected)
    {
        Assert.Equal(expected, BalanceCalculator.IsWithinTolerance(decimal.Parse(difference, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Evaluate_SetsEveryCheckpointAgainstTheAnchorPlusTheMovements()
    {
        (List<BalanceCheckpoint> checkpoints, List<CashMovement> movements) = Scenario();
        BalanceCheckpoint february = Checkpoint(new DateTime(2025, 2, 28), 1090.25m, origin: BalanceOrigin.Csv);
        BalanceCheckpoint march = Checkpoint(new DateTime(2025, 3, 31), 1200.00m, origin: BalanceOrigin.Csv);
        checkpoints.Add(march);
        checkpoints.Add(february);

        IReadOnlyList<CheckpointEvaluation> evaluations = BalanceCalculator.Evaluate(checkpoints, movements);

        Assert.Equal(3, evaluations.Count);
        Assert.Equal((1000.00m, 0m, true), (evaluations[0].Calculated, evaluations[0].Difference, evaluations[0].Matches));
        Assert.Same(february, evaluations[1].Checkpoint);
        Assert.Equal((1090.25m, 0m, true), (evaluations[1].Calculated, evaluations[1].Difference, evaluations[1].Matches));
        Assert.Same(march, evaluations[2].Checkpoint);
        Assert.Equal((1090.25m, 109.75m, false), (evaluations[2].Calculated, evaluations[2].Difference, evaluations[2].Matches));
    }

    [Fact]
    public void Evaluate_ASecondCheckpointOnTheAnchorDayThatDisagreesIsAMismatch()
    {
        BalanceCheckpoint typed = Checkpoint(new DateTime(2025, 1, 31), 1000m, origin: BalanceOrigin.Manual);
        BalanceCheckpoint fromFile = Checkpoint(new DateTime(2025, 1, 31), 990m, origin: BalanceOrigin.Csv);

        IReadOnlyList<CheckpointEvaluation> evaluations = BalanceCalculator.Evaluate(new[] { typed, fromFile }, Array.Empty<CashMovement>());

        CheckpointEvaluation mismatch = Assert.Single(evaluations, e => !e.Matches);
        Assert.Same(fromFile, mismatch.Checkpoint);
        Assert.Equal(-10m, mismatch.Difference);
    }

    [Fact]
    public void Evaluate_AnchorsEachCurrencyOnItsOwn()
    {
        BalanceCheckpoint eur = Checkpoint(new DateTime(2025, 1, 31), 100m);
        BalanceCheckpoint usdAnchor = Checkpoint(new DateTime(2025, 2, 10), 50m, "USD");
        BalanceCheckpoint usdLater = Checkpoint(new DateTime(2025, 2, 20), 45m, "USD");
        List<CashMovement> movements = new()
        {
            Move(new DateTime(2025, 2, 5), -7m, "USD"),
            Move(new DateTime(2025, 2, 15), -5m, "USD"),
        };

        IReadOnlyList<CheckpointEvaluation> evaluations = BalanceCalculator.Evaluate(new[] { usdLater, eur, usdAnchor }, movements);

        Assert.All(evaluations, e => Assert.True(e.Matches));
        Assert.Equal(45m, evaluations.Single(e => e.Checkpoint == usdLater).Calculated);
    }
}
