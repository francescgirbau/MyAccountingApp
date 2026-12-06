namespace MyAccountingApp.Contracts;

/// <summary>
/// What an import does with the cash rows of one file.
/// </summary>
/// <param name="Source">The file name.</param>
/// <param name="New">The rows the import adds.</param>
/// <param name="Existing">The rows already stored, which are not added.</param>
public record ImportFileDto(string Source, int New, int Existing);
