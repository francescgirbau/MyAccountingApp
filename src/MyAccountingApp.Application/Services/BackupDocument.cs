using System.Text.Json.Serialization;
using MyAccountingApp.Domain.Entities;

namespace MyAccountingApp.Application.Services;

/// <summary>
/// The envelope of a backup. Version 1 (no <c>version</c> property) holds the first three sections;
/// version 2 holds every fact. A section is a list of the same rows the data files hold.
/// </summary>
internal sealed class BackupDocument
{
    [JsonPropertyName("version")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Version { get; set; }

    [JsonPropertyName("transactions")]
    public List<Transaction>? Transactions { get; set; }

    [JsonPropertyName("assetTransactions")]
    public List<AssetTransaction>? AssetTransactions { get; set; }

    [JsonPropertyName("optionTransactions")]
    public List<OptionTransaction>? OptionTransactions { get; set; }

    [JsonPropertyName("loans")]
    public List<Loan>? Loans { get; set; }

    [JsonPropertyName("loanMovements")]
    public List<LoanMovement>? LoanMovements { get; set; }

    [JsonPropertyName("accounts")]
    public List<Account>? Accounts { get; set; }

    [JsonPropertyName("rules")]
    public List<SourceRule>? Rules { get; set; }

    [JsonPropertyName("balanceCheckpoints")]
    public List<BalanceCheckpoint>? BalanceCheckpoints { get; set; }
}
