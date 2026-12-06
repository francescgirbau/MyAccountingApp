namespace MyAccountingApp.Application.Interfaces;

/// <summary>
/// What an import does with the cash rows of one file: the rows it adds and the rows already stored that it leaves alone.
/// </summary>
public sealed class ImportFileCount
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImportFileCount"/> class.
    /// </summary>
    /// <param name="source">The file name.</param>
    /// <param name="newRows">The rows the import adds.</param>
    /// <param name="existing">The rows already stored, which are not added.</param>
    public ImportFileCount(string source, int newRows, int existing)
    {
        this.Source = source;
        this.New = newRows;
        this.Existing = existing;
    }

    /// <summary>
    /// Gets the file name.
    /// </summary>
    public string Source { get; }

    /// <summary>
    /// Gets or sets the rows the import adds.
    /// </summary>
    public int New { get; set; }

    /// <summary>
    /// Gets or sets the rows already stored, which are not added.
    /// </summary>
    public int Existing { get; set; }
}
