namespace MyAccountingApp.Domain.Entities;

/// <summary>
/// Assigns to an account every row whose source (the imported file name) matches a pattern.
/// <c>*</c> stands for any run of characters, <c>?</c> for exactly one, and case is ignored.
/// </summary>
public class SourceRule
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SourceRule"/> class.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="pattern">The pattern over the source.</param>
    /// <param name="accountId">The account the matching rows belong to.</param>
    public SourceRule(Guid id, string pattern, Guid accountId)
    {
        this.Id = id;
        this.Pattern = ValidatePattern(pattern);
        this.AccountId = accountId;
    }

    /// <summary>
    /// Gets the identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the pattern over the source.
    /// </summary>
    public string Pattern { get; private set; }

    /// <summary>
    /// Gets the account the matching rows belong to.
    /// </summary>
    public Guid AccountId { get; private set; }

    /// <summary>
    /// Replaces the pattern and the account. The identifier never changes.
    /// </summary>
    /// <param name="pattern">The pattern over the source.</param>
    /// <param name="accountId">The account the matching rows belong to.</param>
    public void Update(string pattern, Guid accountId)
    {
        this.Pattern = ValidatePattern(pattern);
        this.AccountId = accountId;
    }

    /// <summary>
    /// Tells whether a source matches the pattern.
    /// </summary>
    /// <param name="source">The source of a row, or null.</param>
    /// <returns>True when the whole source matches; a row without source matches nothing.</returns>
    public bool Matches(string? source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return false;
        }

        // Iterative wildcard match: on a mismatch, return to the last '*' and let it swallow one more character.
        string pattern = this.Pattern;
        int p = 0;
        int s = 0;
        int starPattern = -1;
        int starSource = 0;
        while (s < source.Length)
        {
            if (p < pattern.Length && pattern[p] == '*')
            {
                starPattern = p++;
                starSource = s;
            }
            else if (p < pattern.Length && (pattern[p] == '?' || SameCharacter(pattern[p], source[s])))
            {
                p++;
                s++;
            }
            else if (starPattern >= 0)
            {
                p = starPattern + 1;
                s = ++starSource;
            }
            else
            {
                return false;
            }
        }

        while (p < pattern.Length && pattern[p] == '*')
        {
            p++;
        }

        return p == pattern.Length;
    }

    private static string ValidatePattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            throw new ArgumentException("The pattern cannot be empty.", nameof(pattern));
        }

        return pattern.Trim();
    }

    private static bool SameCharacter(char left, char right) =>
        char.ToUpperInvariant(left) == char.ToUpperInvariant(right);
}
