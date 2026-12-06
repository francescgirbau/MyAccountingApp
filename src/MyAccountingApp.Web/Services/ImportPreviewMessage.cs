namespace MyAccountingApp.Web.Services;

/// <summary>
/// The wording of the notice shown when an import preview is ready. It says where the confirm button is,
/// because the preview appears below every import card, far from the one the user used.
/// </summary>
public static class ImportPreviewMessage
{
    /// <summary>The element the page scrolls to when a preview is ready.</summary>
    public const string PanelId = "import-preview";

    /// <summary>
    /// Builds the notice of a ready preview.
    /// </summary>
    /// <param name="label">What was previewed, e.g. "Revolut" or "Raw CSV".</param>
    /// <param name="saving">The verb of what confirming does to the data: "imported" or "saved".</param>
    /// <returns>The notice, ending with where to confirm.</returns>
    public static string Ready(string label, string saving = "imported") =>
        $"{label} preview ready — nothing {saving} yet. Review the summary and press \"Confirm & Import\" at the bottom of the preview.";
}
