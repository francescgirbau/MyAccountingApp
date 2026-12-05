namespace MyAccountingApp.Core.Persistence;

/// <summary>
/// A data file exists but cannot be interpreted, and nothing could be recovered from it. The file is
/// left as it is: every repository operation that would overwrite it fails with this same exception.
/// </summary>
public class DataFileUnreadableException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DataFileUnreadableException"/> class.
    /// </summary>
    /// <param name="fileName">The name, without directory, of the unreadable file.</param>
    /// <param name="innerException">The failure found while reading the file.</param>
    public DataFileUnreadableException(string fileName, Exception? innerException = null)
        : base($"The data file '{fileName}' is unreadable. The file has not been modified.", innerException)
    {
        this.FileName = fileName;
    }

    /// <summary>
    /// Gets the name, without directory, of the unreadable file.
    /// </summary>
    public string FileName { get; }
}
