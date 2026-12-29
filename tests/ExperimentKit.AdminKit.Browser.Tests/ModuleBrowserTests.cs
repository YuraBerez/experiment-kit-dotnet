using System.Security.Cryptography;
using Microsoft.Playwright;
using Testcontainers.PostgreSql;

namespace ExperimentKit.AdminKit.Browser.Tests;

/// <summary>
/// The module in a real AdminKit host that uses the packed packages (not project references), driven
/// with Chromium (spec S-ADM-5, S-ADM-7, S-ADM-8, S-ADM-15, S-ADM-21): every page renders, the tab and the two
/// forced-variant dialogs write through the service with a reason, and each page is styled at 360 and
/// 1280 pixels (the stylesheets load, the controls have a border or a background, no horizontal scroll).
/// </summary>
[Trait("Category", "Docker")]
public sealed class ModuleBrowserTests(PackedHost packages) : IClassFixture<PackedHost>, IAsyncLifetime
{
    private const string Password = "correct horse battery staple";

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => postgres.StartAsync();

    public Task DisposeAsync() => postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task S_ADM_5_The_packed_host_renders_every_page_and_each_page_is_styled()
    {
        Assert.Equal(0, Microsoft.Playwright.Program.Main(["install", "chromium"]));
        var connection = postgres.GetConnectionString();
        var environment = new Dictionary<string, string> { ["ADMINKIT_SUPERADMIN_PASSWORD"] = Password };
        var migrate = await packages.RunCommandAsync(connection, environment, "migrate");
        Assert.True(migrate.ExitCode == 0, migrate.Output);
        var create = await packages.RunCommandAsync(connection, environment, "create-superadmin", "--email", "owner@example.com");
        Assert.True(create.ExitCode == 0, create.Output);

        var problems = await packages.RunHostAsync(connection, async origin =>
        {
            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
            var page = await browser.NewPageAsync();
            await SignInAsync(page, origin);
            var found = new List<string>();

            // The list.
            await OpenAsync(page, origin + "/admin/experiments", ".exp-row");
            Assert.Equal(2, await page.Locator(".exp-row").CountAsync());
            found.AddRange(await StyleProblemsAsync(page, "list"));

            // The details page and the reason panel of a status action.
            await OpenAsync(page, origin + "/admin/experiments/view/checkout-button-color", ".exp-summary");
            found.AddRange(await StyleProblemsAsync(page, "details"));
            await page.ClickAsync(".exp-action-stop button");
            await page.Locator(".mud-dialog .exp-reason").WaitForAsync();
            found.AddRange(await StyleProblemsAsync(page, "details with the confirm dialog"));
            await page.ClickAsync(".mud-dialog .exp-reason-confirm button");
            await page.Locator(".mud-dialog .exp-reason-error").WaitForAsync();
            found.AddRange(await StyleProblemsAsync(page, "details with the reason error"));
            await page.ClickAsync(".mud-dialog .exp-reason-cancel button");
            await page.Locator(".mud-dialog").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });

            // Apply now shows, because the host registered a notifier.
            await OpenAsync(page, origin + "/admin/experiments/view/checkout-button-color", ".exp-summary");
            Assert.Equal(1, await page.Locator(".exp-action-applynow").CountAsync());

            // The edit page.
            await OpenAsync(page, origin + "/admin/experiments/edit/checkout-button-color", ".exp-form");
            Assert.True(await page.Locator(".adminkit-page .mud-input-outlined").CountAsync() > 0, "The style check must see text fields.");
            found.AddRange(await StyleProblemsAsync(page, "edit"));
            found.AddRange(await EditLayoutProblemsAsync(page, "edit"));
            await page.FillAsync(".exp-variant-weight-0 input", "20");
            await page.FillAsync(".exp-variant-weight-1 input", "80");
            await page.Locator(".exp-estimate-moved").WaitForAsync();
            found.AddRange(await StyleProblemsAsync(page, "edit with the estimate"));

            // A weight sum below 100 % shows the message and a disabled Save with its reason (S-ADM-22).
            await page.FillAsync(".exp-variant-weight-1 input", "70");
            await page.Locator(".exp-weights-error").WaitForAsync();
            Assert.True(await page.Locator(".exp-save-bar button").First.IsDisabledAsync(), "Save must be disabled while the weights do not add up to 100 %.");
            Assert.Contains("add up to 90 %", await page.Locator(".exp-save-bar").InnerTextAsync(), StringComparison.Ordinal);
            found.AddRange(await StyleProblemsAsync(page, "edit with the weight message"));
            await page.FillAsync(".exp-variant-weight-1 input", "80");

            // The rule editor with the attribute catalog (S-ADM-18, S-ADM-21): lists, then a custom name with the warning.
            await page.ClickAsync(".exp-rule-add button");
            await PickAsync(page, ".exp-cond-attribute-select-0-0", "Plan");
            await page.Locator(".exp-cond-choices-0-0").WaitForAsync();
            await PickAsync(page, ".exp-cond-choices-0-0", "Pro");
            await page.Keyboard.PressAsync("Escape");
            await page.Locator(".exp-cond-operator-0-0 .mud-input").First.ClickAsync();
            await page.Locator(".mud-popover-open .mud-list-item", new PageLocatorOptions { HasText = "is not set" }).WaitForAsync();
            Assert.Equal(4, await page.Locator(".mud-popover-open .mud-list:has(.mud-list-item:has-text('is not set')) .mud-list-item").CountAsync());
            await page.Keyboard.PressAsync("Escape");
            found.AddRange(await StyleProblemsAsync(page, "edit with a list condition"));
            await PickAsync(page, ".exp-cond-attribute-select-0-0", "Custom...");
            await page.FillAsync(".exp-cond-attribute-0-0 input", "loyalty");
            await page.Locator(".exp-cond-unknown").WaitForAsync();
            found.AddRange(await StyleProblemsAsync(page, "edit with the unknown attribute warning"));
            found.AddRange(await EditLayoutProblemsAsync(page, "edit with a rule"));

            // Leaving a changed form asks first (S-ADM-22).
            await page.Locator(".exp-back a, .exp-back button").First.ClickAsync();
            await page.Locator(".mud-dialog").WaitForAsync();
            await page.Locator(".mud-dialog button", new PageLocatorOptions { HasText = "Stay" }).ClickAsync();
            await page.Locator(".mud-dialog").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });
            Assert.Contains("/experiments/edit/", page.Url, StringComparison.Ordinal);

            // The create page.
            await OpenAsync(page, origin + "/admin/experiments/new", ".exp-form");
            found.AddRange(await StyleProblemsAsync(page, "create"));

            // The forced-variants page: add a row with a reason (S-ADM-15).
            await OpenAsync(page, origin + "/admin/experiments/forced/checkout-button-color", ".exp-forced-add");
            found.AddRange(await StyleProblemsAsync(page, "forced variants empty"));
            await page.ClickAsync(".exp-forced-add button");
            await page.FillAsync(".mud-dialog .exp-forced-subject input", "qa-user-1");
            await PickAsync(page, ".mud-dialog .exp-forced-variant", "green");
            await page.FillAsync(".mud-dialog .exp-reason textarea", "release check");
            found.AddRange(await StyleProblemsAsync(page, "forced variants with the dialog"));
            await page.ClickAsync(".mud-dialog .exp-reason-confirm button");
            await page.Locator(".exp-forced-row:has-text('qa-user-1')").WaitForAsync();
            await page.Locator(".mud-dialog").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });
            found.AddRange(await StyleProblemsAsync(page, "forced variants"));

            // The preview page.
            await OpenAsync(page, origin + "/admin/experiments/preview", ".exp-preview-form");
            Assert.Equal(0, await page.Locator(".adminkit-page select").CountAsync());
            found.AddRange(await StyleProblemsAsync(page, "preview before the subject"));
            Assert.True(await page.Locator(".exp-preview-run button").First.IsDisabledAsync(), "Preview must be disabled without a subject.");
            await PickAsync(page, ".exp-preview-extra-0", "Pro");
            await page.Keyboard.PressAsync("Escape");
            await page.FillAsync(".exp-preview-subject input", "user-42");
            await page.ClickAsync(".exp-preview-run button");
            await page.Locator(".exp-preview-result").WaitForAsync();
            found.AddRange(await StyleProblemsAsync(page, "preview"));

            // The user tab (S-ADM-7, S-ADM-8): set a variant for user-42 with a reason.
            await OpenAsync(page, origin + "/admin/users/customer/details?id=user-42", ".adminkit-user-tabs");
            await page.Locator(".adminkit-user-tabs .mud-tab", new PageLocatorOptions { HasText = "Experiments" }).ClickAsync();
            await page.Locator(".exp-user-row:has-text('checkout-button-color')").WaitForAsync();
            found.AddRange(await StyleProblemsAsync(page, "user tab"));
            await page.Locator(".exp-user-row:has-text('checkout-button-color') .exp-user-set").ClickAsync();
            await page.Locator(".mud-dialog .exp-reason").WaitForAsync();
            await PickAsync(page, ".mud-dialog .exp-forced-variant", "green");
            await page.FillAsync(".mud-dialog .exp-reason textarea", "support case 17");
            found.AddRange(await StyleProblemsAsync(page, "user tab with the dialog"));
            await page.ClickAsync(".mud-dialog .exp-reason-confirm button");
            await page.Locator(".exp-user-row:has-text('checkout-button-color'):has-text('Forced')").WaitForAsync();
            return found;
        });

        Assert.True(problems.Count == 0, string.Join(" | ", problems));

        var audit = (await postgres.ExecScriptAsync("SELECT action || ':' || outcome || ':' || coalesce(reason, '') FROM admin.audit_entries WHERE action LIKE 'experiments.%' ORDER BY occurred_at, id;")).Stdout;
        Assert.Contains("experiments.forced.set:attempted", audit, StringComparison.Ordinal);
        Assert.Contains("release check", audit, StringComparison.Ordinal);
        Assert.Contains("support case 17", audit, StringComparison.Ordinal);
    }

    // Opens the MudSelect that the selector finds and clicks the item with this text.
    private static async Task PickAsync(IPage page, string selector, string text)
    {
        await page.Locator(selector + " .mud-input").First.ClickAsync();
        await page.Locator(".mud-popover-open .mud-list-item", new PageLocatorOptions { HasText = text }).First.ClickAsync();
    }

    private static async Task OpenAsync(IPage page, string url, string ready)
    {
        await page.GotoAsync(url);
        await page.Locator(ready).First.WaitForAsync(new LocatorWaitForOptions { Timeout = 30000 });
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    // The first sign-in enrolls the authenticator: the page shows the key, and the code of that key confirms it.
    private static async Task SignInAsync(IPage page, string origin)
    {
        await page.GotoAsync(origin + "/admin/login");
        await page.FillAsync("#adminkit-email", "owner@example.com");
        await page.FillAsync("#adminkit-password", Password);
        await page.ClickAsync("button[type=submit]");
        await page.WaitForURLAsync("**/admin/login/enroll**");
        var key = (await page.Locator(".adminkit-totp-key").InnerTextAsync()).Replace(" ", string.Empty, StringComparison.Ordinal);
        await page.FillAsync("#adminkit-code", TotpCode(key));
        await page.ClickAsync("button[type=submit]");
        await page.Locator("a[href='/admin/']").First.WaitForAsync();
    }

    // RFC 6238: HMAC-SHA1, 6 digits, 30-second steps. The key is the Base32 text of the enrollment page.
    private static string TotpCode(string base32)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var c in base32.TrimEnd('='))
        {
            buffer = (buffer << 5) | alphabet.IndexOf(char.ToUpperInvariant(c), StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }

        var step = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var counter = new byte[8];
        for (var i = 7; i >= 0; i--)
        {
            counter[i] = (byte)(step & 0xFF);
            step >>= 8;
        }

        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA1, bytes.ToArray());
        hmac.AppendData(counter);
        var hash = hmac.GetHashAndReset();
        var offset = hash[^1] & 0x0F;
        var value = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (value % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<List<string>> StyleProblemsAsync(IPage page, string state)
    {
        var found = new List<string>();
        foreach (var width in new[] { 360, 1280 })
        {
            await page.SetViewportSizeAsync(width, 800);
            await page.WaitForTimeoutAsync(400);
            found.AddRange((await page.EvaluateAsync<string[]>(StyleProblems)).Select(p => $"{state} {width}px: {p}"));
        }

        return found;
    }

    private static async Task<List<string>> EditLayoutProblemsAsync(IPage page, string state)
    {
        var found = new List<string>();
        foreach (var width in new[] { 360, 1280 })
        {
            await page.SetViewportSizeAsync(width, 800);
            await page.WaitForTimeoutAsync(400);
            found.AddRange((await page.EvaluateAsync<string[]>(EditLayoutProblems)).Select(p => $"{state} {width}px: {p}"));
        }

        return found;
    }

    // The layout rules of the editor: the section title does not overlap the first field label, a remove button
    // is as tall as the field beside it (wide screens), and the save button text has 4.5:1 contrast.
    private const string EditLayoutProblems = """
        () => {
          const problems = [];
          const rect = el => el.getBoundingClientRect();
          const firstLabel = document.querySelector('.exp-variant-key-0 label');
          const title = [...document.querySelectorAll('.exp-form .adminkit-form-section-title')].find(t => t.textContent.trim() === 'Variants');
          if (title && firstLabel && rect(title).bottom > rect(firstLabel).top + 1) problems.push('the Variants title overlaps the first label');
          const remove = document.querySelector('.exp-variant-remove-0');
          const field = document.querySelector('.exp-variant-key-0 .mud-input-control-input-container');
          if (remove && field && window.innerWidth >= 960 && Math.abs(rect(remove).height - rect(field).height) > 8) problems.push('the remove button and the field differ in height');
          const save = document.querySelector('.exp-save-bar button');
          if (save && !save.disabled) {
            const parse = c => c.match(/[\d.]+/g).slice(0, 3).map(Number);
            const lum = ([r, g, b]) => { const f = v => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }; return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b); };
            const s = getComputedStyle(save);
            const a = lum(parse(s.color)), b = lum(parse(s.backgroundColor));
            const ratio = (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
            if (ratio < 4.5) problems.push('the save button contrast is ' + ratio.toFixed(2));
          }
          const add = document.querySelector('.exp-rule-add');
          if (add && add.closest('.exp-rule-edit')) problems.push('Add rule sits inside a rule card');
          return problems;
        }
        """;

    // Returns the style problems of the page; an empty list is a pass.
    private const string StyleProblems = """
        () => {
          const problems = [];
          const transparent = c => c === 'transparent' || /rgba\(.*,\s*0\)$/.test(c);
          const sheets = [...document.styleSheets].map(s => (s.href || '').split('?')[0]);
          if (!sheets.some(h => /\/adminkit(\.\w+)?\.css$/.test(h))) problems.push('adminkit.css is not loaded');
          if (!sheets.some(h => /\/MudBlazor\.min(\.\w+)?\.css$/.test(h))) problems.push('MudBlazor.min.css is not loaded');
          const visible = el => { const r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0 && getComputedStyle(el).visibility === 'visible'; };
          const background = el => { let e = el; while (e) { const c = getComputedStyle(e).backgroundColor; if (!transparent(c)) return c; e = e.parentElement; } return 'rgb(255, 255, 255)'; };
          const buttons = [...document.querySelectorAll('.adminkit-page .mud-button-root:not(.mud-icon-button), .mud-dialog .mud-button-root:not(.mud-icon-button)')].filter(visible);
          for (const button of buttons) {
            const s = getComputedStyle(button);
            const border = parseFloat(s.borderTopWidth) >= 1 && s.borderTopStyle !== 'none' && !transparent(s.borderTopColor) && s.borderTopColor !== background(button.parentElement);
            const fill = !transparent(s.backgroundColor) && s.backgroundColor !== background(button.parentElement);
            const text = s.color !== background(button.parentElement);
            if (!border && !fill && !text) problems.push('button "' + button.textContent.trim() + '": no border, background or contrast');
          }
          if (document.querySelectorAll('.adminkit-page select, .mud-dialog select').length > 0) problems.push('a native select is on the page');
          for (const icon of [...document.querySelectorAll('.exp-forced-remove, .exp-user-set, .exp-user-remove')].filter(visible)) {
            const r = icon.getBoundingClientRect();
            if (r.width < 40 || r.height < 40) problems.push('an icon button is smaller than 40 px');
            if (!icon.getAttribute('aria-label')) problems.push('an icon button has no label');
          }
          for (const chip of [...document.querySelectorAll('.exp-status .adminkit-status-chip')].filter(visible)) {
            if (!chip.querySelector('svg') || !chip.textContent.trim()) problems.push('a status chip lacks an icon or a text');
          }
          for (const field of [...document.querySelectorAll('.adminkit-page .mud-input-outlined, .mud-dialog .mud-input-outlined')].filter(visible)) {
            const border = field.querySelector('.mud-input-outlined-border');
            const s = border ? getComputedStyle(border) : null;
            if (!s || parseFloat(s.borderTopWidth) < 1 || s.borderTopStyle === 'none') problems.push('a text field has no border');
          }
          for (const table of [...document.querySelectorAll('.adminkit-page table')].filter(visible)) {
            const s = getComputedStyle(table);
            if (s.display === 'none') problems.push('a table is not shown');
          }
          const overflow = document.documentElement.scrollWidth - document.documentElement.clientWidth;
          if (overflow > 0) {
            const wide = [...document.body.querySelectorAll('*')].filter(e => e.getBoundingClientRect().right > document.documentElement.clientWidth + 1).pop();
            problems.push('horizontal overflow of ' + overflow + ' px (' + (wide ? wide.tagName.toLowerCase() + '.' + [...wide.classList].join('.') : '?') + ')');
          }
          return problems;
        }
        """;
}
