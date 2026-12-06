namespace MyAccountingApp.Web.Services;

/// <summary>
/// Builds and reads the address of the unlock screen, which carries the page the user was on
/// so that unlocking the vault brings them back to it.
/// </summary>
public static class UnlockRedirect
{
    private const string UnlockPath = "unlock";
    private const string SetupPath = "setup";
    private const string ReturnUrlKey = "returnUrl";

    /// <summary>
    /// Builds the address of the unlock screen for a user who is on a page.
    /// </summary>
    /// <param name="baseRelativePath">The page the user is on, relative to the base address (no leading slash), with its query.</param>
    /// <returns>The unlock address; it only carries the page to return to when that is not the home page or an auth page.</returns>
    public static string BuildUnlockUrl(string? baseRelativePath)
    {
        string path = (baseRelativePath ?? string.Empty).TrimStart('/');
        if (path.Length == 0 || IsAuthPage(path) || path.StartsWith('#'))
        {
            return "/" + UnlockPath;
        }

        return $"/{UnlockPath}?{ReturnUrlKey}={Uri.EscapeDataString("/" + path)}";
    }

    /// <summary>
    /// Tells whether a page is the unlock or the setup screen.
    /// </summary>
    /// <param name="baseRelativePath">The page, relative to the base address, with or without its query.</param>
    /// <returns>True for <c>unlock</c> and <c>setup</c>, whatever their query.</returns>
    public static bool IsAuthPage(string? baseRelativePath)
    {
        string path = (baseRelativePath ?? string.Empty).TrimStart('/');
        int end = path.IndexOfAny(new[] { '?', '#' });
        if (end >= 0)
        {
            path = path.Substring(0, end);
        }

        path = path.TrimEnd('/');
        return string.Equals(path, UnlockPath, StringComparison.OrdinalIgnoreCase)
            || string.Equals(path, SetupPath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Decides where to go once the vault is unlocked. Only a path inside this app is accepted:
    /// anything else (another site, a protocol-relative address, an auth page) falls back to the home page.
    /// </summary>
    /// <param name="returnUrl">The value of the <c>returnUrl</c> query parameter.</param>
    /// <returns>A local path starting with a slash.</returns>
    public static string ResolveReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrEmpty(returnUrl)
            || returnUrl[0] != '/'
            || (returnUrl.Length > 1 && (returnUrl[1] == '/' || returnUrl[1] == (char)92))
            || returnUrl.Any(char.IsControl)
            || IsAuthPage(returnUrl))
        {
            return "/";
        }

        return returnUrl;
    }
}
