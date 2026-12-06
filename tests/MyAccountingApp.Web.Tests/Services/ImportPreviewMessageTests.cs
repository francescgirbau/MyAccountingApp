using MyAccountingApp.Web.Services;

namespace MyAccountingApp.Web.Tests.Services;

public class ImportPreviewMessageTests
{
    [Fact]
    public void Ready_SaysNothingIsImportedYet_AndWhereTheConfirmButtonIs()
    {
        string message = ImportPreviewMessage.Ready("Revolut");

        Assert.StartsWith("Revolut preview ready", message);
        Assert.Contains("nothing imported yet", message);
        Assert.Contains("Confirm & Import", message);
        Assert.Contains("bottom of the preview", message);
    }

    [Fact]
    public void Ready_ForBalances_SaysNothingIsSavedYet()
    {
        Assert.Contains("nothing saved yet", ImportPreviewMessage.Ready("Balances", "saved"));
    }
}
