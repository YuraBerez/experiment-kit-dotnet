using System.Reflection;
using AdminKit;
using ExperimentKit.AdminKit.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace ExperimentKit.AdminKit.Tests;

/// <summary>Checks on the module as a whole: routes, permissions and the resource strings.</summary>
public class ModuleTests
{
    private static readonly Assembly Module = typeof(ExperimentKitAdminOptions).Assembly;

    [Fact]
    public void ADR_0010_The_module_id_and_the_permission_names_are_frozen()
    {
        Assert.Equal("experiments", ExperimentsModule.ModuleId);
        Assert.Equal(
            ["experiments.read", "experiments.edit", "experiments.forced", "experiments.lifecycle"],
            [ExperimentsPermissions.Read, ExperimentsPermissions.Edit, ExperimentsPermissions.Forced, ExperimentsPermissions.Lifecycle]);
    }

    [Fact]
    public void S_ADM_5_Every_routable_page_has_a_permission_and_a_route_under_the_module_id()
    {
        var pages = Module.GetTypes().Where(t => t.GetCustomAttributes<RouteAttribute>().Any()).ToList();

        Assert.NotEmpty(pages);
        foreach (var page in pages)
        {
            Assert.True(page.GetCustomAttribute<AdminPermissionAttribute>() is not null, page.Name + " has no AdminPermission.");
            foreach (var route in page.GetCustomAttributes<RouteAttribute>())
            {
                Assert.True(route.Template == "/experiments" || route.Template.StartsWith("/experiments/", StringComparison.Ordinal), route.Template);
            }
        }
    }

    [Fact]
    public void S_ADM_1_Only_the_pages_that_write_need_more_than_the_read_permission()
    {
        string Permission(Type page) => page.GetCustomAttribute<AdminPermissionAttribute>()!.Permission;

        Assert.Equal("experiments.read", Permission(typeof(Pages.ExperimentListPage)));
        Assert.Equal("experiments.read", Permission(typeof(Pages.ExperimentDetailsPage)));
        Assert.Equal("experiments.read", Permission(typeof(Pages.ForcedVariantsPage)));
        Assert.Equal("experiments.read", Permission(typeof(Pages.PreviewPage)));
        Assert.Equal("experiments.edit", Permission(typeof(Pages.ExperimentEditPage)));
    }

    [Fact]
    public void Every_resource_key_that_the_code_uses_exists_in_the_resource_file()
    {
        var root = FindRoot();
        var resx = File.ReadAllText(Path.Combine(root, "src", "ExperimentKit.AdminKit", "Resources", "ExperimentsStrings.resx"));
        var keys = System.Text.RegularExpressions.Regex.Matches(resx, "<data name=\"([A-Za-z]+)\"").Select(m => m.Groups[1].Value).ToHashSet();
        var used = Directory.EnumerateFiles(Path.Combine(root, "src", "ExperimentKit.AdminKit"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal)) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "\\b(?:L\\[|localizer\\[)\"([A-Za-z]+)\"(?=[\\],])").Select(m => m.Groups[1].Value))
            .ToHashSet();

        Assert.NotEmpty(used);
        Assert.All(used, k => Assert.Contains(k, keys));
        // Keys that the code builds from a status, a reason or an action name.
        foreach (var name in Enum.GetNames<ExperimentStatus>())
        {
            Assert.Contains("ExperimentsStatus" + name, keys);
        }

        foreach (var name in Enum.GetNames<AssignmentReason>())
        {
            Assert.Contains("ExperimentsReason" + name, keys);
        }

        foreach (var name in new[] { "Start", "Pause", "Resume", "Stop", "Reshuffle", "Delete", "ApplyNow" })
        {
            Assert.Contains("ExperimentsAction" + name, keys);
            Assert.Contains("ExperimentsConfirm" + name, keys);
        }
    }

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ExperimentKit.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("ExperimentKit.slnx not found.");
    }
}
