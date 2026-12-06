namespace MyAccountingApp.Contracts;

/// <summary>A source (imported file name) that no rule assigns to an account.</summary>
public record UnassignedSourceDto(
    string Source,
    int RowCount,
    DateTime FirstDate,
    DateTime LastDate);
