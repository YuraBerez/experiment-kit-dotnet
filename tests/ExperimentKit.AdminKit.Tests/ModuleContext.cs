using AdminKit;
using ExperimentKit.AdminKit.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MudBlazor.Services;

namespace ExperimentKit.AdminKit.Tests;

/// <summary>
/// A bUnit context with the module services, a real manager over the in-memory store, a fake
/// authorization and a recording audit log. Call <see cref="Start"/> before the first render.
/// </summary>
public abstract class ModuleContext : BunitContext, IAsyncLifetime
{
    private readonly NotifierLog notifierLog = new();

    // MudBlazor services (the key interceptor) implement only IAsyncDisposable, so the context disposes
    // asynchronously; a synchronous dispose of the provider would throw.
    public Task InitializeAsync() => Task.CompletedTask;

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    internal RecordingAudit Audit { get; } = new();

    internal RecordingSink Sink { get; } = new();

    internal List<AssignmentsChangedEvent> Changes => notifierLog.Events;

    protected ModuleContext()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSupplyValueFromQueryProvider();
        // The real host registers the confirm dialog with AddAdminKit; its constructor is not public.
        Services.AddScoped(sp => (global::AdminKit.Components.AdminConfirmDialog)Activator.CreateInstance(
            typeof(global::AdminKit.Components.AdminConfirmDialog),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
            null,
            [sp.GetRequiredService<MudBlazor.IDialogService>(), sp.GetRequiredService(typeof(Microsoft.Extensions.Localization.IStringLocalizer<>).MakeGenericType(typeof(global::AdminKit.Components.AdminConfirmDialog).Assembly.GetType("AdminKit.AdminKitStrings")!))],
            null)!);
        // The same for the toast service: the host registers it, and its constructor is not public.
        Services.AddScoped(sp => (global::AdminKit.Components.AdminToast)Activator.CreateInstance(
            typeof(global::AdminKit.Components.AdminToast),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
            null,
            [sp.GetRequiredService<MudBlazor.ISnackbar>(), sp.GetRequiredService(typeof(Microsoft.Extensions.Localization.IStringLocalizer<>).MakeGenericType(typeof(global::AdminKit.Components.AdminConfirmDialog).Assembly.GetType("AdminKit.AdminKitStrings")!))],
            null)!);
        Services.AddLocalization();
        Services.AddOptions<AdminKitOptions>();
        Services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
    }

    /// <summary>The dialog host of MudBlazor.</summary>
    internal IRenderedComponent<MudBlazor.MudDialogProvider> Dialogs { get; private set; } = null!;

    /// <summary>The popover host of MudBlazor: the open list of a select renders here, not inside the page.</summary>
    internal IRenderedComponent<MudBlazor.MudPopoverProvider> Popover { get; private set; } = null!;

    /// <summary>Picks the item with this text in the select that the selector finds (opens the list, then clicks the item).</summary>
    internal void Pick<T>(IRenderedComponent<T> page, string selector, string text)
        where T : Microsoft.AspNetCore.Components.IComponent
    {
        PollUntil(() => page.FindAll(selector).Count > 0, "The select " + selector + " renders.");
        page.Find(selector).MouseDown();
        PollUntil(() => Popover.FindAll(".mud-list-item").Any(i => i.TextContent.Trim() == text), "The list shows " + text + ".");
        Popover.FindAll(".mud-list-item").First(i => i.TextContent.Trim() == text).Click();
    }

    /// <summary>The texts of the items of the select that the selector finds (opens the list and reads it; the list stays open).</summary>
    internal string[] Items<T>(IRenderedComponent<T> page, string selector)
        where T : Microsoft.AspNetCore.Components.IComponent
    {
        PollUntil(() => page.FindAll(selector).Count > 0, "The select " + selector + " renders.");
        page.Find(selector).MouseDown();
        PollUntil(() => Popover.FindAll(".mud-list-item").Count > 0, "The list opens.");
        var items = Popover.FindAll(".mud-list-item").Select(i => i.TextContent.Trim()).ToArray();
        return items;
    }

    // bUnit re-checks a WaitForAssertion only when its component renders. A navigation, a closed dialog or a store
    // write may finish after the last render, so these waits poll the condition on a timer instead.
    internal static void PollUntil(Func<bool> condition, string what) =>
        Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(10)), what);

    // Runs the assertion until it passes or the timeout ends. The last failure is thrown, as WaitForAssertion does.
    internal static void PollAssert(Action assertion)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            try
            {
                assertion();
                return;
            }
            catch (Exception) when (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(10);
            }
        }
    }

    /// <summary>Waits for the dialog of the module, then types the reason and clicks the confirm button of the dialog.</summary>
    internal void Submit(string reason)
    {
        PollUntil(() => Dialogs.FindAll(".exp-reason textarea").Count > 0, "The reason dialog opens.");
        Dialogs.Find(".exp-reason textarea").Input(reason);
        Dialogs.Find(".exp-reason-confirm button").Click();
    }

    /// <summary>Clicks the primary button of the save bar.</summary>
    internal static void Save<T>(IRenderedComponent<T> page)
        where T : Microsoft.AspNetCore.Components.IComponent => page.Find(".exp-save-bar button").Click();

    internal void Start(string[] permissions, IEnumerable<Experiment>? seed = null, bool notifier = false, Action<ExperimentKitAdminOptions>? configure = null)
    {
        var options = new ExperimentKitAdminOptions();
        configure?.Invoke(options);
        Services.AddSingleton<IAdminAuthorization>(new FakeAccess(permissions));
        Services.AddSingleton<IAdminAuditLog>(Audit);
        Services.AddSingleton(options);
        var kit = Services.AddExperimentKit(o => o.ChangeCheckInterval = TimeSpan.FromSeconds(30)).UseInMemoryStore(seed);
        Services.AddSingleton<IExposureSink>(Sink);
        if (notifier)
        {
            Services.AddSingleton(notifierLog);
            kit.AddAssignmentsChangedNotifier<RecordingNotifier>();
        }

        Services.AddScoped<ExperimentReadService>();
        Services.AddScoped<ExperimentAdminService>();
        Services.AddScoped<ForcedVariantService>();
        Popover = Render<MudBlazor.MudPopoverProvider>();
        Dialogs = Render<MudBlazor.MudDialogProvider>();
    }

    /// <summary>Reads an experiment from the store (a helper, so a test does not block on a task).</summary>
    internal Experiment? Stored(string key = "checkout-button-color") => Manager.GetAsync(key).GetAwaiter().GetResult();

    /// <summary>Pauses an experiment behind the back of an open page.</summary>
    internal void PauseBehindThePage(string key = "checkout-button-color") => Manager.PauseAsync(key).GetAwaiter().GetResult();

    internal IExperimentManager Manager => Services.GetRequiredService<IExperimentManager>();

}
