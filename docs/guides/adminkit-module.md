# AdminKit module

`ExperimentKit.AdminKit` adds an "Experiments" module to an [AdminKit](https://www.nuget.org/packages/AdminKit)
admin panel. Operators list, create, edit, start, pause and stop experiments, set forced
variants, and preview the assignment of a user, without a deploy. Each write checks a permission
and writes an audit entry.

## Requirements

- .NET 10. The package targets `net10.0` only.
- AdminKit 1.x or 2.x. The package depends on `AdminKit` `[1.2.0, 3.0.0)`. CI tests 1.2.0, the newest 1.x and the newest 2.x. AdminKit 2.0 renames `UseNpgsql` to `UsePostgreSql`; the examples below use the 2.x name.
- `ExperimentKit` at the same version as `ExperimentKit.AdminKit`, and a store.

## 1. Install

```bash
dotnet add package ExperimentKit.AdminKit --version 1.1.0
dotnet add package ExperimentKit.EntityFrameworkCore.PostgreSql --version 1.1.0
dotnet add package AdminKit --version 2.0.0
dotnet add package AdminKit.PostgreSql --version 2.0.0
```

## 2. Set `RequiresAspNetWebAssets`

The admin shell loads `_framework/blazor.web.js`. A web project without Razor components of its
own does not get that file, so add this property to the project file of your host:

```xml
<PropertyGroup>
  <RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>
</PropertyGroup>
```

Then restore again. Without it, the build shows the warning `ADMINKIT001` and the admin pages do
not work.

## 3. Register the module

Register ExperimentKit and a store, then AdminKit, then the module on the AdminKit builder:

```csharp
using AdminKit;
using ExperimentKit;
using ExperimentKit.AdminKit;

var builder = WebApplication.CreateBuilder(args);

// 1. ExperimentKit and a store. The module calls IExperimentManager.
builder.Services.AddExperimentKit()
    .UsePostgreSql(builder.Configuration.GetConnectionString("Experiments")!)
    .AddAssignmentsChangedNotifier<BroadcastNotifier>();     // optional: shows "Apply now"

// 2. AdminKit, with your user store.
builder.Services.AddAdminKit(options =>
    {
        options.UsePostgreSql(builder.Configuration.GetConnectionString("Admin")!);
        options.TotpIssuer = "Example Admin";
    })
    .AddUserStore<CustomerStore>("customer", type => type.DisplayName = "Customers")
    // 3. The module.
    .AddExperimentKitAdmin(options => options.UserType = "customer");

var app = builder.Build();
if (await app.RunAdminKitCommandsAsync(args))
{
    return;
}

app.MapAdminKit("/admin");
app.Run();
```

`CustomerStore` is the `IAdminUserStore` of your app, and `BroadcastNotifier` is your
`IAssignmentsChangedNotifier` ([Server evaluation](server-evaluation.md#refresh-other-servers-at-once)).
The module and the client endpoints can be in the same host or in two hosts that use the same
database.

Apply the ExperimentKit migrations ([Getting started](getting-started.md#4-apply-the-migrations))
and the AdminKit migrations (see the AdminKit getting-started guide). They use different history
tables.

## Pages

All routes are relative to the AdminKit prefix, for example `/admin`.

| Page | Route | Permission to open it |
|---|---|---|
| List (filter by status) | `/experiments` | `experiments.read` |
| Create | `/experiments/new` | `experiments.edit` |
| Edit | `/experiments/edit/{key}` | `experiments.edit` |
| Details, status actions, Apply now | `/experiments/view/{key}` | `experiments.read` |
| Forced variants | `/experiments/forced/{key}` | `experiments.read` |
| Preview | `/experiments/preview` | `experiments.read` |
| User tab "Experiments" | on the AdminKit user page | `experiments.read` |

The menu group "Experiments" has the items List and Preview. A page permission lets the admin
open the page. Each write checks its own permission again (see below).

The edit page of a `Running` or `Paused` experiment shows the reassignment estimate before the
save: the moved share, the leaving or entering share, and a note when the targeting changed
([Experiments](experiments.md#change-a-running-experiment)).

## Targeting attributes

The rule editor of the create and edit pages and the preview page read a catalog of targeting
attributes. Without a catalog, an operator must know the exact names and values that your app
sets, and a typo makes a rule that never matches. The catalog is
`ExperimentKitAdminOptions.Attributes`. It starts with the built-in attributes:

| Attribute | Kind | Allowed values |
|---|---|---|
| `country` | `String` | None: the operator types the ISO code |
| `platform` | `String` | `ios`, `android`, `web` |
| `appVersion` | `Version` | None: the operator types the version |

Add the attributes that your app sets in `ExperimentSubject.Attributes`, change a built-in entry,
or remove it:

```csharp
.AddExperimentKitAdmin(options =>
{
    options.Attributes.Add(new TargetingAttributeDefinition("plan")
    {
        Label = "Plan",
        Description = "The plan of the account.",
        Values = { new TargetingAttributeValue("free", "Free"), new TargetingAttributeValue("pro", "Pro") },
    });
    options.Attributes.Add(new TargetingAttributeDefinition("seats", TargetingAttributeKind.Number));
    options.Attributes.Add(new TargetingAttributeDefinition("beta", TargetingAttributeKind.Boolean));
    options.Attributes.Add(new TargetingAttributeDefinition("tier") { MultiValue = false, Values = { new("a"), new("b") } });
})
```

| Property of `TargetingAttributeDefinition` | Meaning |
|---|---|
| `Name` | The name in `ExperimentSubject.Attributes` (or a built-in name). 1 to 64 characters, unique |
| `Kind` | `String`, `Number`, `Version` or `Boolean`. It sets the operators |
| `Label` | The text in the lists. The default is `Name` |
| `Description` | A hint for the operator |
| `Values` | The allowed values (value and label). Only a `String` attribute can have them. A value has no comma |
| `MultiValue` | `true` (default): a rule can list several values. `false`: the editor takes one value |

What the editor does:

- **Attribute.** A drop-down list of the catalog, and the entry "Custom...", which keeps the
  free text. An existing rule with a name that is not in the catalog loads as "Custom..." with
  its text and values, and shows a warning (not an error). It saves as before.
- **Operator.** Only the operators that are valid for the kind: `In`, `NotIn`, `Exists` and
  `NotExists` for `String` and `Boolean`; `VersionAtLeast`, `VersionBelow`, `Exists` and
  `NotExists` for `Version`; `NumberAtLeast`, `NumberBelow`, `Exists` and `NotExists` for
  `Number`. A custom attribute has all operators. The operator of a stored rule always stays in
  the list.
- **Values.** For `In` and `NotIn`, a list of the allowed values (`true` and `false` for a
  `Boolean`). A stored value that is not in the list stays selected. Other operators and
  attributes show a text field. `Exists` and `NotExists` show no value.
- **Preview.** The preview page shows a list for each attribute that has allowed values, and a
  text field for the other attributes of the catalog. The field "Other attributes" stays for
  names that are not in the catalog.

`AddExperimentKitAdmin` checks the catalog and throws `InvalidOperationException` for an empty or
duplicate name, a name of more than 64 characters, allowed values on a `Number`, `Version` or
`Boolean` attribute, an empty or duplicate value, or a value with a comma.

The catalog only helps the operator. It does not change how the evaluator matches a rule, the
stored definition or the client contract, so a rule on an attribute that is not in the catalog
still works.

## Permissions

| Permission | For | Built-in role | Sensitive |
|---|---|---|---|
| `experiments.read` | Open the pages and the user tab | Admin, Manager | No |
| `experiments.edit` | Create, update, Apply now | Admin | No |
| `experiments.forced` | Set or remove a forced variant (forced-variants page and user tab) | None | Yes |
| `experiments.lifecycle` | Start, pause, resume, stop, reshuffle, delete a draft | None | Yes |

- A sensitive permission needs an MFA session: the admin must pass the TOTP step in the current
  session.
- No built-in role gets `experiments.forced` or `experiments.lifecycle`. A SuperAdmin has all
  permissions. For other admins, make a custom role in AdminKit (for example "Experiment
  operators") with these permissions, and give the role to the admins who run experiments.
- Without `experiments.forced`, the user tab is read-only.
- The permission names are stored in roles. They do not change between versions.

## The user tab

The module adds the tab "Experiments" to the user detail page of AdminKit. It shows the
experiments of that user, and lets an operator set or remove a forced variant.

- By default, the table lists the experiments in which the user has a variant: the key, the
  status, the variant and the reason (`Assigned` or `Forced`).
- The switch "Show all experiments" also lists the experiments that the user is not in, with the
  reason (`NotTargeted`, `NotInTraffic`, `NotRunning`). An operator can force the user into one of
  them. Stopped experiments are not listed.
- Each row has "Set variant" and, for a forced row, "Remove forced variant". Both ask for a
  reason.

### Options

| Option | Default | Meaning |
|---|---|---|
| `UserType` | `null`: all user types | The AdminKit user type that gets the tab, for example `customer` |
| `ResolveSubjectAsync` | `null`: the subject ID is the AdminKit user ID, with no attributes | Builds the `ExperimentSubject` of a user. It gets the user, the `IServiceProvider` of the Blazor circuit scope and a cancellation token |

Set `ResolveSubjectAsync` when the subject ID of your app is not the AdminKit user ID, or when
your targeting needs attributes (for example `country` or `plan`). Without it, the tab shows a
note for an experiment with targeting rules, because the result can be different from the app.
A forced variant ignores targeting, so a `Forced` row is correct in both cases.

The callback gets the user (`AdminUserRef` with `UserType` and `UserId`), the `IServiceProvider`
and a cancellation token. The provider is the scope of the Blazor circuit of the admin. This
scope lives as long as the browser circuit, not as one HTTP request. So:

- Do not dispose the provider.
- Do not read a scoped `DbContext` from it. It is long-lived and not thread safe. Register
  `IDbContextFactory<T>` and make a context for each call, as in the sample.
- Keep no state in a scoped service that the callback reads. The state can be old after some
  minutes.

```csharp
builder.Services.AddAdminKit(options => options.UsePostgreSql(adminConnectionString))
    .AddExperimentKitAdmin(options =>
    {
        options.UserType = "customer";
        options.ResolveSubjectAsync = async (user, services, ct) =>
        {
            var factory = services.GetRequiredService<IDbContextFactory<AppDbContext>>();
            await using var db = await factory.CreateDbContextAsync(ct);
            var profile = await db.Profiles.AsNoTracking().SingleAsync(p => p.UserId == user.UserId, ct);
            return new ExperimentSubject(user.UserId)
            {
                Country = profile.Country,
                Attributes = new Dictionary<string, string> { ["plan"] = profile.Plan },
            };
        };
    });
```

`AppDbContext` and its `Profiles` set are part of your app. The client-reported attributes (`platform`,
`appVersion`) come from the request of the app, so the tab does not know them. A rule on them
can give another result in the tab than in the app.

## Writes, reasons and audit

Each write is a dialog that calls a module service. The service checks the permission, checks
the reason, and writes an audit entry before and after the `IExperimentManager` call (an
`attempted` entry, then a `succeeded` or `failed` entry). The target of the entry is the
experiment key.

| Action | Audit action name | Permission | Reason |
|---|---|---|---|
| Create | `experiments.create` | `experiments.edit` | Optional |
| Update | `experiments.update` | `experiments.edit` | Optional |
| Start | `experiments.start` | `experiments.lifecycle` | Optional |
| Pause | `experiments.pause` | `experiments.lifecycle` | Optional |
| Resume | `experiments.resume` | `experiments.lifecycle` | Optional |
| Stop | `experiments.stop` | `experiments.lifecycle` | Required |
| Reshuffle | `experiments.reshuffle` | `experiments.lifecycle` | Required |
| Delete a draft | `experiments.delete` | `experiments.lifecycle` | Optional |
| Apply now | `experiments.apply_now` | `experiments.edit` | Required |
| Set a forced variant | `experiments.forced.set` | `experiments.forced` | Required |
| Remove a forced variant | `experiments.forced.remove` | `experiments.forced` | Required |

- A reason has 1 to 1000 characters after trimming. A write without a required reason does not
  run, changes nothing and writes no audit entry.
- The entry of a forced variant change also has the user ID and the forced variant before and
  after (none when the user had no forced variant). AdminKit keeps audit entries append-only, so
  the erasure of one subject does not change them. See
  [Privacy and erasure](privacy.md#audit-entries-of-the-adminkit-module).
- The details page asks for a confirmation before each status action.
- An error of the manager (for example a version conflict) shows as a form error.

## Apply now

The details page shows "Apply now" only when all of these are true:

- the host registered an `IAssignmentsChangedNotifier`;
- the admin has `experiments.edit`;
- the experiment is not `Stopped`.

Apply now adds 1 to the version and calls your notifier with the kind `AppliedNow`. The page
tells the operator that other servers without a broadcast update in about
`ChangeCheckInterval`. See [Server evaluation](server-evaluation.md#apply-now).

## Translations

The module text is in English, in `Resources/ExperimentsStrings.resx` of the package. AdminKit
reads module text from the resources of the module assembly, so your host cannot add a
translation file from its own project. To add a language, open a pull request that adds
`src/ExperimentKit.AdminKit/Resources/ExperimentsStrings.<culture>.resx` (for example
`ExperimentsStrings.de.resx`) with all keys of the English file. A key that has no translation
shows the English text.

## Style

The module ships no stylesheet and no script. It uses the MudBlazor components and the theme of
AdminKit, like the other AdminKit modules.
