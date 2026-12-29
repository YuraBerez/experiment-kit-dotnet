using System.Text.Json;
using AdminKit;

namespace ExperimentKit.AdminKit.Tests;

/// <summary>An authorization that grants a fixed set of permissions.</summary>
internal sealed class FakeAccess(params string[] initial) : IAdminAuthorization
{
    private readonly HashSet<string> granted = [.. initial];

    public Task<bool> HasPermissionAsync(string permission, CancellationToken cancellationToken = default) =>
        Task.FromResult(granted.Contains(permission));

    public Task EnsurePermissionAsync(string permission, CancellationToken cancellationToken = default) =>
        granted.Contains(permission)
            ? Task.CompletedTask
            : throw new AdminForbiddenException(permission, AdminForbiddenReason.MissingPermission);
}

/// <summary>One audit entry as the real log writes it: <c>attempted</c> first, then the result.</summary>
internal sealed record AuditRecord(string Action, string? TargetId, AdminAuditOutcome Outcome, string? Reason, string? Before, string? After);

/// <summary>Records the audit entries in the order that the real log writes them.</summary>
internal sealed class RecordingAudit : IAdminAuditLog
{
    public List<AuditRecord> Entries { get; } = [];

    /// <summary>Runs before the operation of each write, after the attempt is recorded. A test holds a write here.</summary>
    public Func<Task>? Gate { get; set; }

    public Task WriteAsync(AdminAuditEntry entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<T> WriteAroundAsync<T>(AdminAuditEntry entry, Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken) => throw new NotSupportedException();

    public async Task<T> WriteAroundAsync<T>(AdminAuditEntry entry, Func<CancellationToken, Task<T>> operation, Func<T, AdminAuditResult> result, CancellationToken cancellationToken = default)
    {
        Entries.Add(Record(entry, AdminAuditOutcome.Attempted, entry.Reason, null));
        T value;
        try
        {
            if (Gate is not null)
            {
                await Gate();
            }

            value = await operation(cancellationToken);
        }
        catch (Exception e)
        {
            Entries.Add(Record(entry, AdminAuditOutcome.Failed, e.GetType().Name, null));
            throw;
        }

        var mapped = result(value);
        Entries.Add(Record(entry, mapped.Outcome, mapped.Reason ?? entry.Reason, mapped.After));
        return value;
    }

    private static AuditRecord Record(AdminAuditEntry entry, AdminAuditOutcome outcome, string? reason, object? after) =>
        new(entry.Action, entry.TargetId, outcome, reason, Json(entry.Before), Json(after));

    private static string? Json(object? value) => value is null ? null : JsonSerializer.Serialize(value);
}

/// <summary>Records the changes that the manager reports to the host hook.</summary>
internal sealed class NotifierLog
{
    public List<AssignmentsChangedEvent> Events { get; } = [];
}

internal sealed class RecordingNotifier(NotifierLog log) : IAssignmentsChangedNotifier
{
    public Task OnAssignmentsChangedAsync(AssignmentsChangedEvent change, CancellationToken ct)
    {
        log.Events.Add(change);
        return Task.CompletedTask;
    }
}

/// <summary>Records the exposures that reach the sink: a preview must send none.</summary>
internal sealed class RecordingSink : IExposureSink
{
    public List<ExposureEvent> Events { get; } = [];

    public Task OnExposureAsync(ExposureEvent exposure, CancellationToken ct)
    {
        Events.Add(exposure);
        return Task.CompletedTask;
    }
}

/// <summary>Experiments for the tests.</summary>
internal static class Seeds
{
    public static readonly string[] AllPermissions = ["experiments.read", "experiments.edit", "experiments.forced", "experiments.lifecycle"];

    private static readonly DateTimeOffset Created = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    public static Experiment Make(
        string key = "checkout-button-color",
        ExperimentStatus status = ExperimentStatus.Running,
        int version = 3,
        int traffic = 10000,
        IReadOnlyList<Variant>? variants = null,
        IReadOnlyList<TargetingRule>? targeting = null,
        IReadOnlyDictionary<string, string>? forced = null) => new()
        {
            Key = key,
            Name = "Checkout button color",
            Status = status,
            Salt = "a1b2c3d4e5f60708",
            Epoch = 1,
            TrafficBasisPoints = traffic,
            Variants = variants ?? [new Variant("control", 5000), new Variant("green", 5000)],
            Targeting = targeting ?? [],
            ForcedVariants = forced ?? new Dictionary<string, string>(),
            Version = version,
            CreatedAt = Created,
            UpdatedAt = Created,
            StartedAt = status == ExperimentStatus.Draft ? null : Created,
            StoppedAt = status == ExperimentStatus.Stopped ? Created.AddDays(1) : null,
        };
}

/// <summary>A module builder that records the user tab and ignores the rest, so a test can check the registration.</summary>
internal sealed class RecordingModuleBuilder : IAdminModuleBuilder
{
    public string ModuleId => "experiments";

    public Microsoft.Extensions.DependencyInjection.IServiceCollection Services { get; } = new Microsoft.Extensions.DependencyInjection.ServiceCollection();

    public (string Title, string Permission, string? UserType)? UserTab { get; private set; }

    public IAdminModuleBuilder UseStrings<TResources>() => this;

    public IAdminModuleBuilder AddPermission(string name, string description, AdminBuiltInRoles grantTo, bool sensitive = false) => this;

    public IAdminModuleBuilder AddPages(System.Reflection.Assembly assembly) => this;

    public IAdminModuleBuilder AddMenuGroup(string id, string title, string? icon = null, int order = 0) => this;

    public IAdminModuleBuilder AddMenuItem<TPage>(string title, string? group = null, string? icon = null, int order = 0)
        where TPage : Microsoft.AspNetCore.Components.IComponent => this;

    public IAdminModuleBuilder AddUserTab<TComponent>(string title, string permission, string? userType = null, int order = 0)
        where TComponent : Microsoft.AspNetCore.Components.IComponent
    {
        UserTab = (title, permission, userType);
        return this;
    }

    public IAdminModuleBuilder AddDashboardWidget<TComponent>(string title, string permission, int order = 0)
        where TComponent : Microsoft.AspNetCore.Components.IComponent => this;

    public IAdminModuleBuilder AddAction<TTarget>(AdminActionDefinition<TTarget> action)
        where TTarget : notnull => this;

    // AdminKit 0.6 added this member to the interface. The module does not call it.
    public IAdminModuleBuilder AddKeyedDashboardWidget<TComponent>(string key, string title, string permission, int order = 0, AdminWidgetWidth width = default)
        where TComponent : Microsoft.AspNetCore.Components.IComponent => this;
}
