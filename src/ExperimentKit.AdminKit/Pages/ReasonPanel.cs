using ExperimentKit.AdminKit.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using MudBlazor;

namespace ExperimentKit.AdminKit.Pages;

/// <summary>
/// A panel that asks for a reason and a confirmation. The page that owns it runs the write.
/// It is internal and a C# component, because the Razor compiler makes every component public.
/// </summary>
internal sealed class ReasonPanel : ComponentBase
{
    private string? reason;
    private string? error;

    /// <summary>The title of the panel.</summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;

    /// <summary>An optional line under the title.</summary>
    [Parameter]
    public string? Description { get; set; }

    /// <summary>The text of the confirm button.</summary>
    [Parameter, EditorRequired]
    public string ConfirmText { get; set; } = string.Empty;

    /// <summary>The colour of the confirm button.</summary>
    [Parameter]
    public Color ConfirmColor { get; set; } = Color.Primary;

    /// <summary>True when the write needs a reason (1 to 1000 characters).</summary>
    [Parameter]
    public bool Required { get; set; } = true;

    /// <summary>True while the write runs.</summary>
    [Parameter]
    public bool Busy { get; set; }

    /// <summary>Extra fields above the reason.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>Called with the trimmed reason when it is valid.</summary>
    [Parameter]
    public EventCallback<string?> OnConfirm { get; set; }

    /// <summary>Called when the admin cancels.</summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    [Inject]
    private IStringLocalizer<ExperimentsStrings> L { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<MudPaper>(0);
        builder.AddComponentParameter(1, nameof(MudPaper.Outlined), true);
        builder.AddComponentParameter(2, nameof(MudPaper.Class), "pa-3 mb-3 exp-reason-panel");
        builder.AddComponentParameter(3, nameof(MudPaper.UserAttributes), new Dictionary<string, object> { ["role"] = "group", ["aria-label"] = Title });
        builder.AddAttribute(4, nameof(MudPaper.ChildContent), (RenderFragment)BuildBody);
        builder.CloseComponent();
    }

    private void BuildBody(RenderTreeBuilder builder)
    {
        builder.OpenComponent<MudText>(0);
        builder.AddComponentParameter(1, nameof(MudText.Typo), Typo.subtitle1);
        builder.AddAttribute(2, nameof(MudText.ChildContent), (RenderFragment)(b => b.AddContent(0, Title)));
        builder.CloseComponent();

        if (Description is not null)
        {
            builder.OpenComponent<MudText>(3);
            builder.AddComponentParameter(4, nameof(MudText.Typo), Typo.body2);
            builder.AddComponentParameter(5, nameof(MudText.Class), "exp-reason-description");
            builder.AddAttribute(6, nameof(MudText.ChildContent), (RenderFragment)(b => b.AddContent(0, Description)));
            builder.CloseComponent();
        }

        builder.AddContent(7, ChildContent);

        builder.OpenComponent<MudTextField<string>>(8);
        builder.AddComponentParameter(9, nameof(MudTextField<string>.Variant), MudBlazor.Variant.Outlined);
        builder.AddComponentParameter(10, nameof(MudTextField<string>.Value), reason);
        builder.AddComponentParameter(11, nameof(MudTextField<string>.ValueChanged), EventCallback.Factory.Create<string>(this, value => reason = value));
        builder.AddComponentParameter(12, nameof(MudTextField<string>.Label), L[Required ? "ExperimentsReasonLabel" : "ExperimentsReasonOptionalLabel"].Value);
        builder.AddComponentParameter(13, nameof(MudTextField<string>.Lines), 2);
        builder.AddComponentParameter(14, nameof(MudTextField<string>.MaxLength), ReasonRule.MaxLength);
        builder.AddComponentParameter(15, nameof(MudTextField<string>.Immediate), true);
        builder.AddComponentParameter(16, nameof(MudTextField<string>.Class), "exp-reason");
        builder.AddComponentParameter(17, nameof(MudTextField<string>.HelperText), L["ExperimentsReasonHelp", ReasonRule.MaxLength].Value);
        builder.CloseComponent();

        if (error is not null)
        {
            builder.OpenComponent<MudAlert>(18);
            builder.AddComponentParameter(19, nameof(MudAlert.Severity), Severity.Error);
            builder.AddComponentParameter(20, nameof(MudAlert.Dense), true);
            builder.AddComponentParameter(21, nameof(MudAlert.Class), "exp-reason-error mt-2");
            builder.AddAttribute(22, nameof(MudAlert.ChildContent), (RenderFragment)(b => b.AddContent(0, error)));
            builder.CloseComponent();
        }

        builder.OpenElement(23, "div");
        builder.AddAttribute(24, "class", "d-flex mt-2");
        builder.AddAttribute(25, "style", "gap: 8px");
        builder.AddContent(26, (RenderFragment)(b => AddButton(b, MudBlazor.Variant.Text, Color.Default, "exp-reason-cancel", L["ExperimentsCancel"].Value, EventCallback.Factory.Create<MouseEventArgs>(this, () => OnCancel.InvokeAsync()))));
        builder.AddContent(27, (RenderFragment)(b => AddButton(b, MudBlazor.Variant.Filled, ConfirmColor, "exp-reason-confirm", ConfirmText, EventCallback.Factory.Create<MouseEventArgs>(this, ConfirmAsync))));
        builder.CloseElement();
    }

    private void AddButton(RenderTreeBuilder builder, MudBlazor.Variant variant, Color color, string css, string text, EventCallback<MouseEventArgs> click)
    {
        builder.OpenComponent<MudButton>(0);
        builder.AddComponentParameter(1, nameof(MudButton.Variant), variant);
        builder.AddComponentParameter(2, nameof(MudButton.Color), color);
        builder.AddComponentParameter(3, nameof(MudButton.OnClick), click);
        builder.AddComponentParameter(4, nameof(MudButton.Disabled), Busy);
        builder.AddComponentParameter(5, nameof(MudButton.Class), css);
        builder.AddAttribute(6, nameof(MudButton.ChildContent), (RenderFragment)(b => b.AddContent(0, text)));
        builder.CloseComponent();
    }

    private async Task ConfirmAsync()
    {
        try
        {
            var value = Required ? ReasonRule.Require(reason) : ReasonRule.Optional(reason);
            error = null;
            await OnConfirm.InvokeAsync(value);
        }
        catch (ExperimentAdminInputException e)
        {
            // The write did not run, so no service call and no audit entry (spec R-63).
            error = L[e.MessageKey];
        }
    }
}
