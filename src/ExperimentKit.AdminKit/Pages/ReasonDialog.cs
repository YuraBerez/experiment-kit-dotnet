using AdminKit.Components;
using ExperimentKit.AdminKit.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using MudBlazor;

namespace ExperimentKit.AdminKit.Pages;

/// <summary>The result of the write that a <see cref="ReasonDialogContent"/> runs.</summary>
/// <param name="Error">The text to show, or <see langword="null"/> when the write worked.</param>
/// <param name="Close">True to close the dialog even with an error (the page shows the error).</param>
internal sealed record ReasonRunResult(string? Error, bool Close = false)
{
    /// <summary>The write worked: the dialog closes.</summary>
    public static ReasonRunResult Done { get; } = new(null, true);

    /// <summary>The write failed: the dialog stays open and shows the text.</summary>
    public static ReasonRunResult Failed(string error) => new(error);

    /// <summary>The experiment changed since the page read it: the dialog closes and the page shows the text.</summary>
    public static ReasonRunResult Stale(string error) => new(error, true);
}

/// <summary>
/// A confirm dialog that asks for a reason (spec R-63). The page gives the write as <see cref="Run"/>; the dialog
/// checks the reason first, so a bad reason runs no write and writes no audit entry. It is internal and a
/// C# component, because the Razor compiler makes every component public.
/// </summary>
internal sealed class ReasonDialogContent : ComponentBase
{
    private string? reason;
    private string? reasonError;
    private string? runError;
    private bool busy;

    /// <summary>The title of the dialog.</summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;

    /// <summary>An optional line under the title.</summary>
    [Parameter]
    public string? Description { get; set; }

    /// <summary>The text of the confirm button, for example "Stop experiment".</summary>
    [Parameter, EditorRequired]
    public string ConfirmText { get; set; } = string.Empty;

    /// <summary>True for an action that cannot be undone: the confirm button gets the danger look.</summary>
    [Parameter]
    public bool Destructive { get; set; }

    /// <summary>True when the write needs a reason (1 to 1000 characters).</summary>
    [Parameter]
    public bool Required { get; set; } = true;

    /// <summary>Extra fields above the reason.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>The write. It gets the trimmed reason.</summary>
    [Parameter, EditorRequired]
    public Func<string?, Task<ReasonRunResult>> Run { get; set; } = default!;

    [CascadingParameter]
    private IMudDialogInstance? Dialog { get; set; }

    [Inject]
    private IStringLocalizer<ExperimentsStrings> L { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<MudDialog>(0);
        builder.AddComponentParameter(1, nameof(MudDialog.Class), "exp-reason-dialog");
        builder.AddAttribute(2, nameof(MudDialog.TitleContent), (RenderFragment)BuildTitle);
        builder.AddAttribute(3, nameof(MudDialog.DialogContent), (RenderFragment)BuildBody);
        builder.AddAttribute(4, nameof(MudDialog.DialogActions), (RenderFragment)BuildActions);
        builder.CloseComponent();
    }

    private void BuildTitle(RenderTreeBuilder builder)
    {
        builder.OpenComponent<MudText>(0);
        builder.AddComponentParameter(1, nameof(MudText.Typo), Typo.h6);
        builder.AddComponentParameter(2, nameof(MudText.Class), "exp-reason-title");
        builder.AddAttribute(3, nameof(MudText.ChildContent), (RenderFragment)(b => b.AddContent(0, Title)));
        builder.CloseComponent();
    }

    private void BuildBody(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "adminkit-stack");
        if (Description is not null)
        {
            builder.OpenComponent<MudText>(2);
            builder.AddComponentParameter(3, nameof(MudText.Typo), Typo.body2);
            builder.AddComponentParameter(4, nameof(MudText.Class), "exp-reason-description");
            builder.AddAttribute(5, nameof(MudText.ChildContent), (RenderFragment)(b => b.AddContent(0, Description)));
            builder.CloseComponent();
        }

        builder.AddContent(6, ChildContent);

        builder.OpenComponent<MudTextField<string>>(7);
        builder.AddComponentParameter(8, nameof(MudTextField<string>.Variant), MudBlazor.Variant.Outlined);
        builder.AddComponentParameter(9, nameof(MudTextField<string>.Value), reason);
        builder.AddComponentParameter(10, nameof(MudTextField<string>.ValueChanged), EventCallback.Factory.Create<string>(this, value => reason = value));
        builder.AddComponentParameter(11, nameof(MudTextField<string>.Label), L[Required ? "ExperimentsReasonLabel" : "ExperimentsReasonOptionalLabel"].Value);
        builder.AddComponentParameter(12, nameof(MudTextField<string>.Lines), 2);
        builder.AddComponentParameter(13, nameof(MudTextField<string>.MaxLength), ReasonRule.MaxLength);
        builder.AddComponentParameter(14, nameof(MudTextField<string>.Counter), ReasonRule.MaxLength);
        builder.AddComponentParameter(15, nameof(MudTextField<string>.Immediate), true);
        builder.AddComponentParameter(16, nameof(MudTextField<string>.Class), "exp-reason");
        builder.AddComponentParameter(17, nameof(MudTextField<string>.Disabled), busy);
        builder.AddComponentParameter(18, nameof(MudTextField<string>.HelperText), L["ExperimentsReasonHelp", ReasonRule.MaxLength].Value);
        builder.CloseComponent();

        if (reasonError is not null)
        {
            builder.AddContent(19, (RenderFragment)(b => AddError(b, "exp-reason-error", reasonError)));
        }

        if (runError is not null)
        {
            builder.AddContent(20, (RenderFragment)(b => AddError(b, "exp-run-error", runError)));
        }

        builder.CloseElement();
    }

    private static void AddError(RenderTreeBuilder builder, string css, string text)
    {
        builder.OpenComponent<MudAlert>(0);
        builder.AddComponentParameter(1, nameof(MudAlert.Severity), Severity.Error);
        builder.AddComponentParameter(2, nameof(MudAlert.Dense), true);
        builder.AddComponentParameter(3, nameof(MudAlert.Class), css);
        builder.AddAttribute(4, nameof(MudAlert.ChildContent), (RenderFragment)(b => b.AddContent(0, text)));
        builder.CloseComponent();
    }

    private void BuildActions(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "span");
        builder.AddAttribute(1, "class", "exp-reason-cancel");
        builder.AddContent(2, (RenderFragment)(b => AddButton(b, AdminButtonKind.Quiet, L["ExperimentsCancel"].Value, EventCallback.Factory.Create<MouseEventArgs>(this, CancelAsync))));
        builder.CloseElement();
        builder.OpenElement(3, "span");
        builder.AddAttribute(4, "class", "exp-reason-confirm");
        builder.AddContent(5, (RenderFragment)(b => AddButton(b, Destructive ? AdminButtonKind.Danger : AdminButtonKind.Primary, ConfirmText, EventCallback.Factory.Create<MouseEventArgs>(this, ConfirmAsync))));
        builder.CloseElement();
    }

    private void AddButton(RenderTreeBuilder builder, AdminButtonKind kind, string text, EventCallback<MouseEventArgs> click)
    {
        builder.OpenComponent<AdminButton>(0);
        builder.AddComponentParameter(1, nameof(AdminButton.Kind), kind);
        builder.AddComponentParameter(2, nameof(AdminButton.Disabled), busy);
        builder.AddComponentParameter(3, nameof(AdminButton.OnClick), click);
        builder.AddAttribute(4, nameof(AdminButton.ChildContent), (RenderFragment)(b => b.AddContent(0, text)));
        builder.CloseComponent();
    }

    private Task CancelAsync()
    {
        // A write that runs keeps the dialog open: Cancel does nothing while busy.
        if (!busy)
        {
            Dialog?.Cancel();
        }

        return Task.CompletedTask;
    }

    private async Task ConfirmAsync()
    {
        // A second click while the write runs does not start a second write.
        if (busy)
        {
            return;
        }

        string? value;
        try
        {
            value = Required ? ReasonRule.Require(reason) : ReasonRule.Optional(reason);
            reasonError = null;
        }
        catch (ExperimentAdminInputException e)
        {
            // The write did not run, so no service call and no audit entry (spec R-63).
            reasonError = L[e.MessageKey];
            return;
        }

        busy = true;
        runError = null;
        // Esc, the close button and the backdrop do nothing while the write runs, so the dialog outlives the write
        // and can show its failure.
        await SetClosableAsync(false);
        StateHasChanged();
        ReasonRunResult result;
        try
        {
            result = await Run(value);
        }
        catch
        {
            busy = false;
            await SetClosableAsync(true);
            throw;
        }

        busy = false;
        runError = result.Error;
        if (result.Close || result.Error is null)
        {
            Dialog?.Close(DialogResult.Ok(true));
            return;
        }

        await SetClosableAsync(true);
    }

    private async Task SetClosableAsync(bool closable)
    {
        if (Dialog is not null)
        {
            await Dialog.SetOptionsAsync(ReasonDialog.OptionsFor(closable));
        }
    }
}

/// <summary>Opens a <see cref="ReasonDialogContent"/>.</summary>
internal static class ReasonDialog
{
    /// <summary>
    /// The options of the dialogs of this module: Esc and the close button cancel, the backdrop does not. While a write
    /// runs, the dialog is not closable (<paramref name="closable"/> is false), so Esc and the close button do nothing.
    /// </summary>
    public static DialogOptions OptionsFor(bool closable) => new()
    {
        CloseButton = closable,
        CloseOnEscapeKey = closable,
        BackdropClick = false,
        MaxWidth = MaxWidth.Small,
        FullWidth = true,
    };

    /// <summary>Shows the dialog. The write runs inside it, so the page reacts to the outcome in its own callback.</summary>
    public static Task<IDialogReference> ShowAsync(IDialogService dialogs, ReasonDialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(request);
        var parameters = new DialogParameters<ReasonDialogContent>
        {
            { x => x.Title, request.Title },
            { x => x.Description, request.Description },
            { x => x.ConfirmText, request.ConfirmText },
            { x => x.Destructive, request.Destructive },
            { x => x.Required, request.Required },
            { x => x.Run, request.Run },
        };
        return dialogs.ShowAsync<ReasonDialogContent>(null, parameters, OptionsFor(true));
    }
}

/// <summary>What <see cref="ReasonDialog.ShowAsync"/> shows.</summary>
internal sealed record ReasonDialogRequest(string Title, string ConfirmText, Func<string?, Task<ReasonRunResult>> Run)
{
    /// <summary>An optional line under the title.</summary>
    public string? Description { get; init; }

    /// <summary>True for an action that cannot be undone.</summary>
    public bool Destructive { get; init; }

    /// <summary>True when the write needs a reason.</summary>
    public bool Required { get; init; } = true;
}
