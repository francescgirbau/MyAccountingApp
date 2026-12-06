using MyAccountingApp.Web.Services;

namespace MyAccountingApp.Web.Tests.Services;

public class UnlockRedirectTests
{
    [Theory]
    [InlineData("accounts", "/unlock?returnUrl=%2Faccounts")]
    [InlineData("/accounts", "/unlock?returnUrl=%2Faccounts")]
    [InlineData("reports/2025", "/unlock?returnUrl=%2Freports%2F2025")]
    [InlineData("transactions?year=2024&month=3", "/unlock?returnUrl=%2Ftransactions%3Fyear%3D2024%26month%3D3")]
    public void BuildUnlockUrl_CarriesThePageTheUserWasOn(string page, string expected)
    {
        Assert.Equal(expected, UnlockRedirect.BuildUnlockUrl(page));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("unlock")]
    [InlineData("unlock?returnUrl=%2Faccounts")]
    [InlineData("setup")]
    [InlineData("#top")]
    public void BuildUnlockUrl_CarriesNothing_FromTheHomePageOrAnAuthPage(string? page)
    {
        Assert.Equal("/unlock", UnlockRedirect.BuildUnlockUrl(page));
    }

    [Theory]
    [InlineData("unlock", true)]
    [InlineData("/unlock", true)]
    [InlineData("Unlock/", true)]
    [InlineData("unlock?returnUrl=%2Faccounts", true)]
    [InlineData("setup", true)]
    [InlineData("accounts", false)]
    [InlineData("accounts?next=unlock", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsAuthPage_IgnoresTheQuery(string? page, bool expected)
    {
        Assert.Equal(expected, UnlockRedirect.IsAuthPage(page));
    }

    [Theory]
    [InlineData("/accounts", "/accounts")]
    [InlineData("/transactions?year=2024&month=3", "/transactions?year=2024&month=3")]
    [InlineData("/", "/")]
    public void ResolveReturnUrl_AcceptsAPathOfTheApp(string returnUrl, string expected)
    {
        Assert.Equal(expected, UnlockRedirect.ResolveReturnUrl(returnUrl));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("accounts")]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example/")]
    [InlineData("/\\evil.example")]
    [InlineData("/unlock")]
    [InlineData("/setup?x=1")]
    [InlineData("/accounts\r\nSet-Cookie: x")]
    public void ResolveReturnUrl_FallsBackToHome_ForAnythingElse(string? returnUrl)
    {
        Assert.Equal("/", UnlockRedirect.ResolveReturnUrl(returnUrl));
    }
}
