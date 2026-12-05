using System.Net;
using System.Text.Json;

namespace MyAccountingApp.Api.Tests;

/// <summary>
/// In Development (dotnet run, Visual Studio) the API serves the Blazor WASM UI from the
/// Web project's static web assets, with no files copied into wwwroot.
/// </summary>
public class WebHostingTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory factory;

    public WebHostingTests(ApiWebApplicationFactory factory)
    {
        this.factory = factory;
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/unlock")]
    public async Task ClientRoute_ReturnsTheBlazorHostPage(string path)
    {
        HttpClient client = this.factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("_framework/blazor.webassembly.js", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/_framework/blazor.webassembly.js")]
    [InlineData("/_content/MudBlazor/MudBlazor.min.js")]
    [InlineData("/_content/MudBlazor/MudBlazor.min.css")]
    [InlineData("/MyAccountingApp.Web.styles.css")]
    [InlineData("/css/app.css")]
    public async Task HostPageAsset_IsServed(string path)
    {
        HttpClient client = this.factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task EveryBootResource_IsServed()
    {
        HttpClient client = this.factory.CreateClient();
        using JsonDocument boot = JsonDocument.Parse(await client.GetStringAsync("/_framework/blazor.boot.json"));
        List<string> files = new List<string>();
        CollectResourceFiles(boot.RootElement.GetProperty("resources"), files);

        List<string> failures = new List<string>();
        foreach (string file in files)
        {
            string path = file.StartsWith("_content/", StringComparison.Ordinal) ? $"/{file}" : $"/_framework/{file}";
            HttpResponseMessage response = await client.GetAsync(path);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                failures.Add($"{(int)response.StatusCode} {path}");
            }
        }

        Assert.Contains(files, file => file.EndsWith(".wasm", StringComparison.Ordinal));
        Assert.Empty(failures);
    }

    // The "resources" node nests groups at several depths; its leaves are "file name": "sha256-...".
    private static void CollectResourceFiles(JsonElement node, List<string> files)
    {
        foreach (JsonProperty property in node.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                CollectResourceFiles(property.Value, files);
            }
            else if (property.Value.ToString().StartsWith("sha256-", StringComparison.Ordinal))
            {
                files.Add(property.Name);
            }
        }
    }
}
