using AdminKit;
using ExperimentKit.AdminKit.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.Localization;
using MudBlazor;

namespace ExperimentKit.AdminKit.Pages;

/// <summary>
/// The dialog to set or remove a forced variant (spec R-61b, R-63). The user tab and the
/// forced-variants page use it. It is internal and a C# component, because the Razor compiler
/// makes every component public.
/// </summary>
internal sealed class ForcedVariantPanel : ComponentBase
{
    private string? subjectId;
    private string? variant;
    private string? error;
    private bool busy;

    /// <summary>The experiment as the page read it. Its version is the expected version.</summary>
    [Parameter, EditorRequired]
    public Experiment Experiment { get; set; } = default!;

    /// <summary>The subject ID, or <see langword="null"/> to ask for it.</summary>
    [Parameter]
    public string? SubjectId { get; set; }

    /// <summary>True to remove the forced variant, false to set one.</summary>
    [Parameter]
    public bool Remove { get; set; }

    /// <summary>Called with the changed experiment after a successful write.</summary>
    [Parameter]
    public EventCallback<Experiment> OnDone { get; set; }

    /// <summary>Called with the message when the experiment changed since the page read it, so the page reloads.</summary>
    [Parameter]
    public EventCallback<string> OnConflict { get; set; }

    /// <summary>Called when the admin cancels.</summary>
    [Parameter]
    public EventCallback OnCancel { get; set; }

    [Inject]
    private IStringLocalizer<ExperimentsStrings> L { get; set; } = default!;

    [Inject]
    private ForcedVariantService Forced { get; set; } = default!;

    protected override void OnParametersSet() => variant ??= Experiment.Variants.Count > 0 ? Experiment.Variants[0].Key : null;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<ReasonPanel>(0);
        builder.AddComponentParameter(1, nameof(ReasonPanel.Title), Remove ? L["ExperimentsForcedRemoveTitle", SubjectId ?? string.Empty].Value : L["ExperimentsForcedSetTitle", Experiment.Key].Value);
        builder.AddComponentParameter(2, nameof(ReasonPanel.ConfirmText), Remove ? L["ExperimentsForcedRemove"].Value : L["ExperimentsForcedSet"].Value);
        builder.AddComponentParameter(3, nameof(ReasonPanel.Busy), busy);
        builder.AddComponentParameter(4, nameof(ReasonPanel.OnConfirm), EventCallback.Factory.Create<string?>(this, ConfirmAsync));
        builder.AddComponentParameter(5, nameof(ReasonPanel.OnCancel), OnCancel);
        builder.AddAttribute(6, nameof(ReasonPanel.ChildContent), (RenderFragment)BuildFields);
        builder.CloseComponent();
    }

    private void BuildFields(RenderTreeBuilder builder)
    {
        if (!Remove)
        {
            if (SubjectId is null)
            {
                builder.OpenComponent<MudTextField<string>>(0);
                builder.AddComponentParameter(1, nameof(MudTextField<string>.Variant), MudBlazor.Variant.Outlined);
                builder.AddComponentParameter(2, nameof(MudTextField<string>.Value), subjectId);
                builder.AddComponentParameter(3, nameof(MudTextField<string>.ValueChanged), EventCallback.Factory.Create<string>(this, value => subjectId = value));
                builder.AddComponentParameter(4, nameof(MudTextField<string>.Label), L["ExperimentsSubjectId"].Value);
                builder.AddComponentParameter(5, nameof(MudTextField<string>.MaxLength), ExperimentSubject.MaxIdLength);
                builder.AddComponentParameter(6, nameof(MudTextField<string>.Immediate), true);
                builder.AddComponentParameter(7, nameof(MudTextField<string>.Class), "exp-forced-subject mb-2");
                builder.CloseComponent();
            }
            else
            {
                builder.OpenComponent<MudText>(8);
                builder.AddComponentParameter(9, nameof(MudText.Typo), Typo.body2);
                builder.AddComponentParameter(10, nameof(MudText.Class), "exp-forced-user");
                builder.AddAttribute(11, nameof(MudText.ChildContent), (RenderFragment)(b => b.AddContent(0, $"{L["ExperimentsSubjectId"].Value}: {SubjectId}")));
                builder.CloseComponent();
            }

            builder.OpenElement(12, "label");
            builder.AddAttribute(13, "class", "mud-input-label");
            builder.AddAttribute(14, "for", "exp-forced-variant");
            builder.AddContent(15, L["ExperimentsVariant"].Value);
            builder.CloseElement();

            builder.OpenElement(16, "select");
            builder.AddAttribute(17, "id", "exp-forced-variant");
            builder.AddAttribute(18, "style", ExperimentText.SelectStyle);
            builder.AddAttribute(19, "class", "exp-forced-variant exp-select");
            builder.AddAttribute(20, "value", BindConverter.FormatValue(variant));
            builder.AddAttribute(21, "onchange", EventCallback.Factory.CreateBinder<string?>(this, value => variant = value, variant));
            foreach (var item in Experiment.Variants)
            {
                builder.OpenElement(22, "option");
                builder.AddAttribute(23, "value", item.Key);
                builder.AddContent(24, item.Key);
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        if (error is not null)
        {
            builder.OpenComponent<MudAlert>(25);
            builder.AddComponentParameter(26, nameof(MudAlert.Severity), Severity.Error);
            builder.AddComponentParameter(27, nameof(MudAlert.Dense), true);
            builder.AddComponentParameter(28, nameof(MudAlert.Class), "exp-forced-error mb-2");
            builder.AddAttribute(29, nameof(MudAlert.ChildContent), (RenderFragment)(b => b.AddContent(0, error)));
            builder.CloseComponent();
        }
    }

    private async Task ConfirmAsync(string? reason)
    {
        busy = true;
        error = null;
        try
        {
            var subject = SubjectId ?? subjectId?.Trim() ?? string.Empty;
            var changed = Remove
                ? await Forced.RemoveAsync(Experiment, subject, reason, default)
                : await Forced.SetAsync(Experiment, subject, variant ?? string.Empty, reason, default);
            await OnDone.InvokeAsync(changed);
        }
        catch (Exception e) when (e is ExperimentKitException or ExperimentAdminInputException or AdminForbiddenException or ArgumentException)
        {
            error = ExperimentText.ForException(e, L);
            if (ExperimentText.IsConflict(e))
            {
                await OnConflict.InvokeAsync(error);
            }
        }
        finally
        {
            busy = false;
        }
    }
}
