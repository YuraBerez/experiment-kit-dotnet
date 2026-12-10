# Anonymous users

This guide tells you how to run an experiment for a user who did not sign in, for example on an
onboarding screen, and which parts of the request you can trust.

## The default: no anonymous subjects

The endpoints require an authenticated user. The default resolver, `ClaimsSubjectResolver`,
takes the subject ID from the `sub` claim (or else the `NameIdentifier` claim). An anonymous
request has no such claim.

- Without `AllowAnonymous()`, an anonymous call gets `401` from your authentication.
- With `AllowAnonymous()` and the default resolver, an anonymous call gets `400` ("No experiment
  subject").

ExperimentKit ships no anonymous resolver. You choose how a device gets its subject ID.

## Why the subject ID matters

The subject ID selects the variant. If the client can choose the ID, the client can try IDs
until it gets the variant that it wants. With the exposure endpoint, it can also send exposures
for the IDs of other users.

| Subject ID | Can the client choose its variant? | Use it for |
|---|---|---|
| A claim of a signed-in user | No | All experiments |
| An ID that your server issued and can verify | Only by many new IDs (limit the rate) | Tests of the user interface before sign-in |
| An ID that the client sends as it is (a raw install ID header) | Yes | Low-stakes tests of the user interface only |

Do not use a client-chosen ID for an experiment on prices, access or payments.

## Pattern 1 (recommended): a guest token from your authentication

If your authentication server can issue a token for a guest (an anonymous account), the device
signs in as a guest at the first start. The token has a `sub` claim, for example
`guest-5b0c...`. Then the default resolver works with no change, and you do not call
`AllowAnonymous()`.

## Pattern 2: a device token that your API issues

Your API issues a token at the first start of the app. The token protects a random install ID
with ASP.NET Core Data Protection, so the client cannot make or change it. A resolver verifies
the token.

### Issue the token

```csharp
app.MapPost("/devices", (IDataProtectionProvider protection) =>
{
    var installId = Guid.NewGuid().ToString("N");
    var token = protection.CreateProtector("experiment-device").Protect(installId);
    return Results.Ok(new { token });
}).AllowAnonymous();   // add a rate limit to this endpoint
```

The app keeps the token on the device and sends it in the header `X-Device-Token`.

### Resolve the subject

The resolver uses the claims for a signed-in user, and the device token for an anonymous one:

```csharp
using System.Security.Cryptography;
using ExperimentKit;
using ExperimentKit.AspNetCore;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

public sealed class DeviceSubjectResolver(
    IOptions<ExperimentKitEndpointOptions> options,
    IDataProtectionProvider protection) : ISubjectResolver
{
    private readonly ClaimsSubjectResolver claims = new(options);
    private readonly IDataProtector protector = protection.CreateProtector("experiment-device");

    public async ValueTask<ExperimentSubject?> ResolveAsync(HttpContext context, CancellationToken ct)
    {
        // A signed-in user: the subject comes from the claims, as with the default resolver.
        if (await claims.ResolveAsync(context, ct) is { } user)
        {
            return user;
        }

        // An anonymous device: only a token that this API issued is accepted.
        var token = context.Request.Headers["X-Device-Token"].ToString();
        if (token.Length == 0)
        {
            return null;    // the endpoint gives 400
        }

        string installId;
        try
        {
            installId = protector.Unprotect(token);
        }
        catch (CryptographicException)
        {
            return null;    // a token that this API did not issue
        }

        // The same attributes as for a user: the platform, app version and country headers, and
        // EnrichSubject. Do not build the subject by hand, or a guest misses the experiments
        // that target the country or a custom attribute.
        return await claims.BuildSubjectAsync(context, "device-" + installId, ct);
    }
}
```

The prefix `device-` keeps a device ID apart from a user ID.

`ClaimsSubjectResolver.BuildSubjectAsync` reads the platform, app version and trusted country
headers and then runs `EnrichSubject`, the same path as for a signed-in user. A guest so gets the
same attributes. `EnrichSubject` runs for the guest too, so check there that the request is
anonymous before you read a user record.

### Register it

```csharp
builder.Services.AddExperimentKit()
    .UsePostgreSql(connectionString)
    .AddEndpoints()
    .AddSubjectResolver<DeviceSubjectResolver>();   // replaces the default resolver

// ...

app.MapExperimentKit("/experiments").AllowAnonymous();
```

`AddSubjectResolver` replaces the default resolver. The resolver is a scoped service. Keep the
Data Protection keys in a shared store if you have more than one server, or a token from one
server fails on another.

## Sign-in changes the subject

ExperimentKit stores no assignment. The variant comes from the subject ID. When an anonymous
user signs in, the subject ID changes from `device-...` to the user ID. The new ID has other
buckets, so the user can get another variant. ExperimentKit cannot merge the two subjects.

Choose one of these approaches for each experiment:

| Approach | How | Result |
|---|---|---|
| An experiment for the anonymous part only | Your resolver adds a trusted attribute, for example `signedIn` = `false`. The experiment has the condition `signedIn In false`. | The anonymous user is in the experiment. After sign-in, the user is not targeted and sees the default. |
| The device as the subject everywhere | Your resolver uses the device token also for a signed-in user. | The variant stays after sign-in. One user on two devices can get two variants. |
| Accept the change | Use the default resolver after sign-in. | Some users see two variants. Remove them from the analysis. |

For an onboarding test, the first approach is usually correct: the experiment ends at sign-in.

In the analytics tool, a user who signs in has events with the device ID and with the user ID.
Many tools join them (for example Amplitude merges the device ID with the user ID). Then one user
can have exposures of two variants of one experiment. Remove these users from the analysis of
that experiment.

## What not to trust

- **A subject ID that the client sends as it is.** Use a token that your server issued and
  verifies, or a claim.
- **`platform` and `appVersion`.** They come from client headers. Use them only for targeting that
  a client may select.
- **A `country` header from the client.** Set `TrustedCountryHeader` only for a header that your
  proxy writes and removes from client requests.
- **A custom attribute in the query, the body or a header.** The endpoints never read them. Add
  custom attributes only in `EnrichSubject` or in your resolver, from your own data.
- **Exposures from an anonymous client.** With the exposure endpoint, a client with a
  client-chosen ID can post exposures for other IDs. The device token prevents this, because the
  client cannot make a token for another ID.
