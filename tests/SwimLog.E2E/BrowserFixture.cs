namespace SwimLog.E2E;

/// <summary>Runs only against a running app: set SWIMLOG_E2E_URL (./smoke.sh starts a throwaway copy and sets it).</summary>
public sealed class E2EFactAttribute : FactAttribute
{
    public static string? BaseUrl => Environment.GetEnvironmentVariable("SWIMLOG_E2E_URL")?.TrimEnd('/');

    public E2EFactAttribute()
    {
        if (string.IsNullOrEmpty(BaseUrl))
            Skip = "Browser tests run via ./smoke.sh (or set SWIMLOG_E2E_URL to a running SwimLog).";
    }
}

/// <summary>One headless Chrome (the installed one, so nothing is downloaded) shared by all browser tests.</summary>
public sealed class BrowserFixture : IAsyncLifetime
{
    private IPlaywright? _playwright;
    public IBrowser Browser { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        if (E2EFactAttribute.BaseUrl is null) return;
        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync(new() { Channel = "chrome", Headless = true });
    }

    public async Task DisposeAsync()
    {
        if (_playwright is null) return;
        await Browser.CloseAsync();
        _playwright.Dispose();
    }

    /// <summary>A fresh page at phone size or desktop size, with console errors collected.</summary>
    public async Task<(IPage Page, List<string> Errors)> NewPageAsync(bool phone = false)
    {
        var context = await Browser.NewContextAsync(new()
        {
            BaseURL = E2EFactAttribute.BaseUrl,
            ViewportSize = phone ? new() { Width = 390, Height = 844 } : new() { Width = 1100, Height = 900 },
            HasTouch = phone,
            IsMobile = phone,
        });
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.Console += (_, msg) => { if (msg.Type == "error") errors.Add(msg.Text); };
        page.PageError += (_, error) => errors.Add(error);
        return (page, errors);
    }
}

[CollectionDefinition(Name)]
public sealed class BrowserCollection : ICollectionFixture<BrowserFixture>
{
    public const string Name = "Browser";
}
