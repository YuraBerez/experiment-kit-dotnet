namespace ExperimentKit.AdminKit.Internal;

/// <summary>The permission names of the module. They are stored in roles, so a rename breaks hosts.</summary>
internal static class ExperimentsPermissions
{
    public const string Read = "experiments.read";

    public const string Edit = "experiments.edit";

    public const string Forced = "experiments.forced";

    public const string Lifecycle = "experiments.lifecycle";
}
