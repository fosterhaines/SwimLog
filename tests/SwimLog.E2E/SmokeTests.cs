using System.Text.RegularExpressions;

namespace SwimLog.E2E;

/// <summary>
/// The app as you use it: the real container, a real browser. Guards against the app rendering but not
/// responding (the missing blazor.web.js bug), and walks the main flow end to end.
/// </summary>
[Collection(BrowserCollection.Name)]
public class SmokeTests(BrowserFixture browser)
{
    /// <summary>
    /// Pages render on the server first and become interactive a moment later; a click before that is lost.
    /// So retry the click until its effect shows up.
    /// </summary>
    private static async Task ClickUntilAsync(ILocator target, ILocator appears)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            await target.ClickAsync();
            try
            {
                await Expect(appears).ToBeVisibleAsync(new() { Timeout = 500 });
                return;
            }
            catch (PlaywrightException) { }
        }
        await Expect(appears).ToBeVisibleAsync();   // fail with Playwright's message
    }

    [E2EFact]
    public async Task The_page_becomes_interactive()
    {
        var (page, errors) = await browser.NewPageAsync();
        var script = await page.APIRequest.GetAsync("/_framework/blazor.web.js");
        Assert.True(script.Ok, $"blazor.web.js returned {script.Status}: the app would render but nothing would respond.");

        await page.GotoAsync("/");
        await page.WaitForFunctionAsync("() => typeof window.Blazor === 'object'");
        Assert.Empty(errors);
    }

    [E2EFact]
    public async Task Log_a_workout_find_it_and_delete_it_on_a_phone()
    {
        var (page, errors) = await browser.NewPageAsync(phone: true);
        var title = "Smoke " + Guid.NewGuid().ToString("N")[..8];

        // Log it in Text mode.
        await page.GotoAsync("/workouts/new");
        await ClickUntilAsync(page.GetByRole(AriaRole.Button, new() { Name = "Text", Exact = true }), page.Locator("textarea.shorthand"));
        await page.GetByPlaceholder("e.g. Broken 300s").FillAsync(title);
        await page.GetByPlaceholder("e.g. Broken 300s").BlurAsync();
        await page.Locator("textarea.shorthand").FillAsync("Warm-up\n200 easy\n\nMain set\n10x100 fast @1:30");
        await Expect(page.Locator(".text-status .ok")).ToContainTextAsync("1,200");
        await page.GetByRole(AriaRole.Button, new() { Name = "Save workout" }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex("/workouts/[0-9a-f-]{36}$"));
        await Expect(page.Locator("h1")).ToHaveTextAsync(title);

        // Find it by typing in the search box (debounced, then the URL follows).
        await page.GotoAsync("/");
        await page.WaitForFunctionAsync("() => typeof window.Blazor === 'object'");
        var search = page.Locator("input.search");
        for (var attempt = 0; attempt < 20 && !page.Url.Contains("q="); attempt++)
        {
            await search.FillAsync(title);
            await page.WaitForTimeoutAsync(600);
        }
        await Expect(page.Locator(".match-count")).ToHaveTextAsync("1 workout matches");

        // Open and delete it.
        await page.GetByRole(AriaRole.Link, new() { Name = title, Exact = true }).ClickAsync();   // not the row's "Log again: …" link
        await ClickUntilAsync(page.GetByRole(AriaRole.Button, new() { Name = "Delete", Exact = true }),
            page.GetByRole(AriaRole.Button, new() { Name = "Delete workout" }));
        await page.GetByRole(AriaRole.Button, new() { Name = "Delete workout" }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex("/$"));

        await page.GotoAsync("/?q=" + Uri.EscapeDataString(title));
        await Expect(page.GetByText("No workouts match.")).ToBeVisibleAsync();
        Assert.Empty(errors);
    }

    [E2EFact]
    public async Task Every_page_renders_without_errors()
    {
        var (page, errors) = await browser.NewPageAsync();
        foreach (var path in new[] { "/", "/stats", "/progress", "/templates", "/templates/new", "/import", "/workouts/new" })
        {
            var response = await page.GotoAsync(path);
            Assert.True(response!.Ok, $"{path} returned {response.Status}");
            await page.WaitForFunctionAsync("() => typeof window.Blazor === 'object'");
            await Expect(page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
            await Expect(page.Locator("h1")).ToBeVisibleAsync();
        }
        Assert.Empty(errors);
    }
}
