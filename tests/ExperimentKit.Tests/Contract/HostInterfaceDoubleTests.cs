using System.Reflection;
using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Contract;

/// <summary>
/// ADR-0010 and ADR-0020 of AdminKit: a public interface that a host implements can get a new member in a
/// minor release only as a default interface member with a correct default. The default has a test, and
/// the test double of the interface implements the new member itself, so a test never runs on the default by mistake.
/// </summary>
public class HostInterfaceDoubleTests
{
    /// <summary>The host interfaces of the core package and the test double of each.</summary>
    public static TheoryData<Type, Type> Doubles() => new()
    {
        { typeof(IExposureSink), typeof(RecordingSink) },
        { typeof(IExperimentStore), typeof(ScriptedStore) },
        { typeof(IAssignmentsChangedNotifier), typeof(RecordingNotifier) },
    };

    /// <summary>
    /// The default interface members of the core package, each with the test that checks its default.
    /// Add an entry with the name of the test when a minor release adds one.
    /// </summary>
    private static readonly Dictionary<string, string> DefaultMembersWithTests = new()
    {
        ["IExperimentStore.RemoveSubjectAsync"] = "DefaultRemoveSubjectStoreTests.S_PRIV_4_The_default_member_removes_the_subject_one_experiment_at_a_time",
    };

    [Fact]
    public void Every_default_interface_member_of_the_core_package_has_a_test_of_its_default()
    {
        var defaults = typeof(IExposureSink).Assembly.GetExportedTypes()
            .Where(t => t.IsInterface)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m => !m.IsAbstract))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(DefaultMembersWithTests.Keys.Order(StringComparer.Ordinal), defaults);
    }

    [Fact]
    public void Every_default_member_names_an_existing_test_method()
    {
        var testAssembly = typeof(HostInterfaceDoubleTests).Assembly;
        var methods = testAssembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (member, test) in DefaultMembersWithTests)
        {
            Assert.True(methods.Contains(test), $"{member} names the test {test}, which is not a test method of the test assembly.");
        }
    }

    [Theory]
    [MemberData(nameof(Doubles))]
    public void The_test_double_of_a_host_interface_implements_each_member_itself(Type contract, Type testDouble)
    {
        Assert.True(contract.IsAssignableFrom(testDouble));
        var map = testDouble.GetInterfaceMap(contract);

        for (var i = 0; i < map.InterfaceMethods.Length; i++)
        {
            var target = map.TargetMethods[i];
            Assert.True(
                target is not null && target.DeclaringType == testDouble,
                $"{testDouble.Name} must implement {contract.Name}.{map.InterfaceMethods[i].Name} itself, not use the default body (ADR-0010).");
        }
    }
}
