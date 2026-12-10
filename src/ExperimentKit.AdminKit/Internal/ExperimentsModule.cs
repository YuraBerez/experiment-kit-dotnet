using AdminKit;
using ExperimentKit.AdminKit.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MudBlazor;

namespace ExperimentKit.AdminKit.Internal;

/// <summary>The AdminKit module with the ID <c>experiments</c> (spec R-61).</summary>
internal sealed class ExperimentsModule(ExperimentKitAdminOptions options) : IAdminModule
{
    public const string ModuleId = "experiments";

    public string Id => ModuleId;

    public string DisplayName => "ExperimentsTitle";

    public void Configure(IAdminModuleBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder
            .UseStrings<ExperimentsStrings>()
            .AddPermission(ExperimentsPermissions.Read, "ExperimentsPermissionRead", AdminBuiltInRoles.Admin | AdminBuiltInRoles.Manager)
            .AddPermission(ExperimentsPermissions.Edit, "ExperimentsPermissionEdit", AdminBuiltInRoles.Admin)
            .AddPermission(ExperimentsPermissions.Forced, "ExperimentsPermissionForced", AdminBuiltInRoles.None, sensitive: true)
            .AddPermission(ExperimentsPermissions.Lifecycle, "ExperimentsPermissionLifecycle", AdminBuiltInRoles.None, sensitive: true)
            .AddPages(typeof(ExperimentsModule).Assembly)
            .AddMenuGroup(ModuleId, "ExperimentsTitle", Icons.Material.Outlined.Science, 1200)
            .AddMenuItem<ExperimentListPage>("ExperimentsMenuList", ModuleId, order: 1)
            .AddMenuItem<PreviewPage>("ExperimentsMenuPreview", ModuleId, order: 2)
            .AddUserTab<ExperimentsUserTab>("ExperimentsTab", ExperimentsPermissions.Read, options.UserType);

        builder.Services.AddSingleton(options);
        builder.Services.TryAddScoped<ExperimentReadService>();
        builder.Services.TryAddScoped<ExperimentAdminService>();
        builder.Services.TryAddScoped<ForcedVariantService>();
    }
}
