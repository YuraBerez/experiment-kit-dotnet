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
    public Func<Experiment, Task>? OnDone { get; set; }

    /// <summary>Called with the message when the experiment changed since the page read it, so the page reloads.</summary>
    [Parameter]
    public Func<string, Task>? OnConflict { get; set; }

    [Inject]
    private IStringLocalizer<ExperimentsStrings> L { get; set; } = default!;

    [Inject]
    private ForcedVariantService Forced { get; set; } = default!;

    /// <summary>Opens the dialog.</summary>
    public static Task<IDialogReference> ShowAsync(IDialogService dialogs, Experiment experiment, string? subjectId, bool remove, Func<Experiment, Task> onDone, Func<string, Task> onConflict)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        var parameters = new DialogParameters<ForcedVariantPanel>
        {
            { x => x.Experiment, experiment },
            { x => x.SubjectId, subjectId },
            { x => x.Remove, remove },
            { x => x.OnDone, onDone },
            { x => x.OnConflict, onConflict },
        };
        return dialogs.ShowAsync<ForcedVariantPanel>(null, parameters, ReasonDialog.OptionsFor(true));
    }

    protected override void OnParametersSet() => variant ??= Experiment.Variants.Count > 0 ? Experiment.Variants[0].Key : null;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenComponent<ReasonDialogContent>(0);
        builder.AddComponentParameter(1, nameof(ReasonDialogContent.Title), Remove ? L["ExperimentsForcedRemoveTitle", SubjectId ?? string.Empty].Value : L["ExperimentsForcedSetTitle", Experiment.Key].Value);
        builder.AddComponentParameter(2, nameof(ReasonDialogContent.ConfirmText), Remove ? L["ExperimentsForcedRemove"].Value : L["ExperimentsForcedSet"].Value);
        builder.AddComponentParameter(3, nameof(ReasonDialogContent.Destructive), Remove);
        builder.AddComponentParameter(4, nameof(ReasonDialogContent.Run), (Func<string?, Task<ReasonRunResult>>)ConfirmAsync);
        builder.AddAttribute(5, nameof(ReasonDialogContent.ChildContent), (RenderFragment)BuildFields);
        builder.CloseComponent();
    }

    private void BuildFields(RenderTreeBuilder builder)
    {
        if (Remove)
        {
            return;
        }

        if (SubjectId is null)
        {
            builder.OpenComponent<MudTextField<string>>(0);
            builder.AddComponentParameter(1, nameof(MudTextField<string>.Variant), MudBlazor.Variant.Outlined);
            builder.AddComponentParameter(2, nameof(MudTextField<string>.Value), subjectId);
            builder.AddComponentParameter(3, nameof(MudTextField<string>.ValueChanged), EventCallback.Factory.Create<string>(this, value => subjectId = value));
            builder.AddComponentParameter(4, nameof(MudTextField<string>.Label), L["ExperimentsSubjectId"].Value);
            builder.AddComponentParameter(5, nameof(MudTextField<string>.MaxLength), ExperimentSubject.MaxIdLength);
            builder.AddComponentParameter(6, nameof(MudTextField<string>.Required), true);
            builder.AddComponentParameter(7, nameof(MudTextField<string>.Immediate), true);
            builder.AddComponentParameter(8, nameof(MudTextField<string>.Class), "exp-forced-subject");
            builder.CloseComponent();
        }
        else
        {
            builder.OpenComponent<MudText>(9);
            builder.AddComponentParameter(10, nameof(MudText.Typo), Typo.body2);
            builder.AddComponentParameter(11, nameof(MudText.Class), "exp-forced-user adminkit-break-all");
            builder.AddAttribute(12, nameof(MudText.ChildContent), (RenderFragment)(b => b.AddContent(0, $"{L["ExperimentsSubjectId"].Value}: {SubjectId}")));
            builder.CloseComponent();
        }

        builder.OpenComponent<MudSelect<string>>(13);
        builder.AddComponentParameter(14, nameof(MudSelect<string>.Variant), MudBlazor.Variant.Outlined);
        builder.AddComponentParameter(15, nameof(MudSelect<string>.Label), L["ExperimentsVariant"].Value);
        builder.AddComponentParameter(16, nameof(MudSelect<string>.Value), variant);
        builder.AddComponentParameter(17, nameof(MudSelect<string>.ValueChanged), EventCallback.Factory.Create<string>(this, value => variant = value));
        builder.AddComponentParameter(18, nameof(MudSelect<string>.Class), "exp-forced-variant");
        builder.AddAttribute(19, nameof(MudSelect<string>.ChildContent), (RenderFragment)BuildVariants);
        builder.CloseComponent();
    }

    private void BuildVariants(RenderTreeBuilder builder)
    {
        foreach (var item in Experiment.Variants)
        {
            builder.OpenComponent<MudSelectItem<string>>(0);
            builder.AddComponentParameter(1, nameof(MudSelectItem<string>.Value), item.Key);
            builder.AddAttribute(2, nameof(MudSelectItem<string>.ChildContent), (RenderFragment)(b => b.AddContent(0, item.Key)));
            builder.CloseComponent();
        }
    }

    private async Task<ReasonRunResult> ConfirmAsync(string? reason)
    {
        try
        {
            var subject = SubjectId ?? subjectId?.Trim() ?? string.Empty;
            var changed = Remove
                ? await Forced.RemoveAsync(Experiment, subject, reason, default)
                : await Forced.SetAsync(Experiment, subject, variant ?? string.Empty, reason, default);
            if (OnDone is not null)
            {
                await OnDone(changed);
            }

            return ReasonRunResult.Done;
        }
        catch (Exception e) when (e is ExperimentKitException or ExperimentAdminInputException or AdminForbiddenException or ArgumentException)
        {
            var error = ExperimentText.ForException(e, L);
            if (ExperimentText.IsConflict(e))
            {
                if (OnConflict is not null)
                {
                    await OnConflict(error);
                }

                return ReasonRunResult.Stale(error);
            }

            return ReasonRunResult.Failed(error);
        }
    }
}
