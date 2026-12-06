namespace MyAccountingApp.Domain.Exceptions;

/// <summary>
/// Thrown when an account cannot be deleted because rules or data still depend on it.
/// </summary>
public class AccountInUseException : InvalidOperationException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AccountInUseException"/> class.
    /// </summary>
    /// <param name="message">What still depends on the account.</param>
    public AccountInUseException(string message)
        : base(message)
    {
    }
}
