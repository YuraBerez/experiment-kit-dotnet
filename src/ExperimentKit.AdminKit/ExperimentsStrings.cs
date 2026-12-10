using Microsoft.Extensions.Localization;

// The host's LocalizationOptions.ResourcesPath is global. These attributes keep the lookup at
// Resources/ExperimentsStrings.resx whatever the host sets.
[assembly: ResourceLocation("Resources")]
[assembly: RootNamespace("ExperimentKit.AdminKit")]

namespace ExperimentKit.AdminKit;

/// <summary>The marker type of the resources of the module.</summary>
internal sealed class ExperimentsStrings
{
    private ExperimentsStrings()
    {
    }
}
