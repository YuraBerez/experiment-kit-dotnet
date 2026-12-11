using AdminKit;
using ExperimentKit.AdminKit.Internal;

namespace ExperimentKit.AdminKit;

/// <summary>The options of the ExperimentKit AdminKit module (spec R-61a, R-61c).</summary>
public sealed class ExperimentKitAdminOptions
{
    /// <summary>
    /// The AdminKit user type that gets the tab "Experiments" on its detail page, for example
    /// <c>customer</c>. When it is <see langword="null"/>, the tab shows for every user type
    /// (spec R-61a).
    /// </summary>
    public string? UserType { get; set; }

    /// <summary>
    /// Builds the <see cref="ExperimentSubject"/> of an AdminKit user, so the user tab evaluates the
    /// experiments for the same subject that the application evaluates (spec R-61c). When it is
    /// <see langword="null"/>, the subject ID is <see cref="AdminUserRef.UserId"/> and the subject has no
    /// attributes. Set it when the subject ID of the application is not the AdminKit user ID, or when
    /// targeting needs attributes such as <c>country</c>. The <see cref="IServiceProvider"/> argument
    /// is the provider of the Blazor circuit scope of the admin. This scope lives as long as the
    /// browser circuit, not as one HTTP request. Do not dispose the provider. Do not read a
    /// scoped <c>DbContext</c> from it: it is long-lived and not thread safe. Use
    /// <c>IDbContextFactory&lt;T&gt;</c> and make a context for each call. Keep no state in a scoped
    /// service that the callback reads.
    /// </summary>
    public Func<AdminUserRef, IServiceProvider, CancellationToken, Task<ExperimentSubject>>? ResolveSubjectAsync { get; set; }

    /// <summary>
    /// The targeting attributes that the rule editor and the preview page offer (spec R-61e). The list starts
    /// with the built-in attributes <c>country</c>, <c>platform</c> and <c>appVersion</c>. Add the attributes
    /// that your application sets in <c>ExperimentSubject.Attributes</c>, change a built-in entry, or remove it.
    /// The catalog only helps the operator. A rule can still name an attribute that is not in the list, and
    /// the evaluator does not read the catalog. <c>AddExperimentKitAdmin</c> throws
    /// <see cref="InvalidOperationException"/> for a catalog with a duplicate or empty name or with wrong values.
    /// </summary>
    public IList<TargetingAttributeDefinition> Attributes { get; } = AttributeCatalog.CreateBuiltIns();
}
