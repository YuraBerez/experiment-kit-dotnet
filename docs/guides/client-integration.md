# Client integration

This guide tells you how a client app (web or mobile) reads its variants and sends exposures to
your analytics tool. This is the primary path: the server sends no exposure, and the event comes
from the place where the user sees the variant.

```text
client ── GET /experiments/assignments ──► your API (ExperimentKit)
client shows the variant ── exposure event ──► analytics tool
```

## The endpoints

`MapExperimentKit("/experiments")` maps these endpoints. All of them require an authenticated
user, unless you call `AllowAnonymous()` on the group ([Anonymous users](anonymous-users.md)).

| Method and path | Result | Exposure to the server sink |
|---|---|---|
| `GET /experiments/assignments` | All assignments of the user, with an `ETag` | No |
| `GET /experiments/assignments/{key}` | One assignment. Add `?track=false` to send no exposure. | Yes, if you registered a sink |
| `POST /experiments/exposures` | Only when `MapExposureEndpoint = true` ([Server evaluation](server-evaluation.md)) | Yes |

Use `GET /experiments/assignments` in your client. It sends no exposure, and one call gives all
variants.

### Request headers

| Header | Required | Meaning |
|---|---|---|
| `Authorization` | Yes | The authentication of your app. The subject ID is the `sub` claim (or `NameIdentifier`). |
| `X-Client-Platform` | No | `ios`, `android`, `web` or another value. Used by `platform` targeting. |
| `X-Client-Version` | No | The app version, for example `2.3.0`. Used by `appVersion` targeting. |
| `If-None-Match` | No | The `ETag` of the last `200` response |

The header names of the platform and the version are options (`PlatformHeader`,
`AppVersionHeader`). The client can send any value in these headers, so use them only for
targeting that a client may select.

### Responses

`200 OK`, `Content-Type: application/json`, with the headers `ETag` and `Cache-Control: no-store`:

```json
{
  "assignments": [
    {
      "experiment": "checkout-button-color",
      "variant": "control",
      "payload": { "color": "blue" },
      "reason": "assigned",
      "deduplicationKey": "checkout-button-color:1:control:user-42"
    }
  ]
}
```

- The list has only the experiments in which the user has a variant. The `reason` is `assigned`
  or `forced`. An experiment that is not in the list means "show the default experience". The
  client cannot see the keys of the other experiments.
- `payload` is the JSON of the variant (an object, an array, a number or a string), or `null`. It
  is not a JSON string.
- The property names and their order are a contract. A change is a breaking change.

`GET /experiments/assignments/{key}` gives one object with the same fields and also
`inExperiment`:

```json
{"experiment":"checkout-button-color","variant":null,"payload":null,"reason":"notTargeted","inExperiment":false,"deduplicationKey":null}
```

Its `reason` can also be `notFound`, `notRunning`, `notTargeted`, `notInTraffic` or
`unavailable`. In all of them, `variant`, `payload` and `deduplicationKey` are `null`.

Other results:

| Status | When |
|---|---|
| `304 Not Modified` | `If-None-Match` has the current tag. No body. |
| `400 Bad Request` | The request has no subject, for example an anonymous call (problem details) |
| `401`, `403` | Your authentication and authorization |

## The ETag and the cache on the client

The `ETag` is a hash of the response body. It changes only when the assignments of this user
change: a variant, a payload, a reason, a deduplication key, or the list of experiments. A change
of an experiment that the user is not in does not change it.

The server evaluates each request, so a `304` is as fresh as a `200`. The server stores nothing
for the tag. The response has `Cache-Control: no-store`, so your client keeps the tag itself.
Do not rely on an HTTP cache.

Recommended client behavior:

1. Keep the last assignments and the last `ETag`. You can store them on the device, so that the
   first screen after a restart does not wait for the network.
2. Refresh at start, when the app comes to the foreground, and after sign-in. Send
   `If-None-Match` with the last tag.
3. On `304`, keep what you have. On an error or no network, keep what you have, or show the
   default experience if you have nothing.
4. Apply a new variant on the next screen, not on the screen that the user looks at, so the
   screen does not change under the user.
5. Clear the assignments and the tag at sign-out and when another user signs in. The assignments
   belong to one subject.

A change that an operator makes reaches your API servers after about the change check interval
(10 seconds by default). Then the next refresh of the client gets it. For a faster update, see
[push to devices](server-evaluation.md#push-a-change-to-devices).

## When to send an exposure

An exposure tells the analytics tool "this user saw this variant". The analysis compares the
users of each variant from their first exposure.

- Send it when the user sees the variant, not when the client gets the assignment. If the user
  never opens the checkout screen, do not send an exposure for the checkout experiment.
- Send it for each variant the same way. If the client sends the exposure for `green` on screen
  load and for `control` on a button tap, the groups are not comparable.
- Send one exposure for each `deduplicationKey`. The key is
  `experiment:epoch:variant:subjectId`. It does not change until the variant or the epoch
  changes. Give it to the analytics tool as the idempotency key of the event.
- Send the `reason`. Remove the events with the reason `forced` (QA users) from the analysis.
- Send nothing for an experiment that is not in the list.

## Map the exposure to your analytics tool

Use one event name for all experiments and put the experiment in the properties. An example for
Amplitude:

| Amplitude field | Value |
|---|---|
| Event type | `Experiment Exposure` |
| `user_id` | The same ID as the subject ID, so the exposure and the conversion events join |
| Event property `experiment` | `experiment` (`checkout-button-color`) |
| Event property `variant` | `variant` (`control`) |
| Event property `reason` | `reason` (`assigned` or `forced`) |
| Event property `deduplication_key` | `deduplicationKey` |
| `insert_id` | `deduplicationKey` |

Amplitude drops an event with the same `device_id` and `insert_id` as an event of the last 7
days ([HTTP V2 API](https://amplitude.com/docs/apis/analytics/http-v2)). Do not use the event
type `$exposure`: Amplitude Experiment uses it for its own flags.

To read the result, make a funnel or a segmentation chart: the first step is
`Experiment Exposure` where `experiment = checkout-button-color` and `reason = assigned`, grouped
by `variant`. The next step is your conversion event.

Other tools work the same way. Mixpanel, PostHog and a data warehouse need the same four
properties and a deduplication on `deduplication_key`.

## Web example (TypeScript)

The client keeps the assignments in memory. It uses `fetch` and no library.

```typescript
export interface Assignment {
  experiment: string;
  variant: string;
  payload: unknown;              // the JSON payload of the variant, or null
  reason: "assigned" | "forced";
  deduplicationKey: string;
}

export class ExperimentClient {
  private etag: string | null = null;
  private assignments: Assignment[] = [];
  private readonly sent = new Set<string>();
  private readonly baseUrl: string;
  private readonly getToken: () => Promise<string>;
  private readonly sendExposure: (assignment: Assignment) => void;

  constructor(
    baseUrl: string,
    getToken: () => Promise<string>,
    sendExposure: (assignment: Assignment) => void,
  ) {
    this.baseUrl = baseUrl;
    this.getToken = getToken;
    this.sendExposure = sendExposure;
  }

  /** Call at start, when the app comes to the foreground, and after sign-in. */
  async refresh(): Promise<void> {
    const headers: Record<string, string> = {
      Authorization: `Bearer ${await this.getToken()}`,
      "X-Client-Platform": "web",
      "X-Client-Version": "2.3.0",
    };
    if (this.etag !== null) {
      headers["If-None-Match"] = this.etag;
    }

    const response = await fetch(`${this.baseUrl}/experiments/assignments`, { headers });
    if (response.status === 304 || !response.ok) {
      return; // No change, or an error: keep the assignments that you have.
    }

    const body = (await response.json()) as { assignments: Assignment[] };
    this.assignments = body.assignments;
    this.etag = response.headers.get("ETag");
  }

  /** The assignment of an experiment, or undefined: then show the default experience. */
  get(experiment: string): Assignment | undefined {
    return this.assignments.find((a) => a.experiment === experiment);
  }

  /** Call when the user sees the variant. Sends one exposure for each deduplication key. */
  exposed(assignment: Assignment): void {
    if (!this.sent.has(assignment.deduplicationKey)) {
      this.sent.add(assignment.deduplicationKey);
      this.sendExposure(assignment);
    }
  }

  /** Call at sign-out and when another user signs in. */
  clear(): void {
    this.etag = null;
    this.assignments = [];
  }
}
```

With Amplitude (`@amplitude/analytics-browser`):

```typescript
import * as amplitude from "@amplitude/analytics-browser";
import { ExperimentClient } from "./experiments";

const experiments = new ExperimentClient("https://api.example.com", getAccessToken, (assignment) =>
  amplitude.track(
    "Experiment Exposure",
    {
      experiment: assignment.experiment,
      variant: assignment.variant,
      reason: assignment.reason,
      deduplication_key: assignment.deduplicationKey,
    },
    { insert_id: assignment.deduplicationKey },
  ),
);

await experiments.refresh();
const button = experiments.get("checkout-button-color");
const color = (button?.payload as { color?: string } | null)?.color ?? "blue";
if (button) {
  experiments.exposed(button); // the user sees the button now
}
// Use `color` for the button.
```

`getAccessToken` is the function of your app that gives the access token of the user.

If the web app and the API have different origins, your CORS policy must permit the request
headers `Authorization`, `If-None-Match`, `X-Client-Platform` and `X-Client-Version`, and must
expose the response header `ETag`. Without `ETag` in the exposed headers, the browser hides the
tag from the script, and each refresh gets a `200`:

```csharp
builder.Services.AddCors(options => options.AddPolicy("web", policy => policy
    .WithOrigins("https://app.example.com")
    .WithHeaders("Authorization", "If-None-Match", "X-Client-Platform", "X-Client-Version")
    .WithExposedHeaders("ETag")));
```

## iOS example (Swift)

```swift
import Foundation

struct Assignment: Decodable {
    let experiment: String
    let variant: String
    let payload: [String: String]?   // use the type of your payloads
    let reason: String               // "assigned" or "forced"
    let deduplicationKey: String
}

private struct AssignmentList: Decodable {
    let assignments: [Assignment]
}

actor ExperimentClient {
    private let baseURL: URL
    private var etag: String?
    private var assignments: [Assignment] = []
    private var sent: Set<String> = []

    init(baseURL: URL) {
        self.baseURL = baseURL
    }

    /// Call at start, when the app comes to the foreground, and after sign-in.
    func refresh(token: String, appVersion: String) async {
        var request = URLRequest(url: baseURL.appendingPathComponent("experiments/assignments"))
        request.cachePolicy = .reloadIgnoringLocalCacheData
        request.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        request.setValue("ios", forHTTPHeaderField: "X-Client-Platform")
        request.setValue(appVersion, forHTTPHeaderField: "X-Client-Version")
        if let etag {
            request.setValue(etag, forHTTPHeaderField: "If-None-Match")
        }

        guard let (data, response) = try? await URLSession.shared.data(for: request),
              let http = response as? HTTPURLResponse,
              http.statusCode == 200,
              let list = try? JSONDecoder().decode(AssignmentList.self, from: data)
        else {
            return  // 304, an error or no network: keep the assignments that you have.
        }

        assignments = list.assignments
        etag = http.value(forHTTPHeaderField: "ETag")
    }

    /// The assignment of an experiment, or nil: then show the default experience.
    func assignment(for experiment: String) -> Assignment? {
        assignments.first { $0.experiment == experiment }
    }

    /// Call when the user sees the variant. Returns true one time for each deduplication key.
    func markExposed(_ assignment: Assignment) -> Bool {
        sent.insert(assignment.deduplicationKey).inserted
    }

    /// Call at sign-out and when another user signs in.
    func clear() {
        etag = nil
        assignments = []
    }
}
```

When `markExposed` returns `true`, send the exposure to your analytics SDK with the
`deduplicationKey` as the insert ID.

## Android and Flutter example (Dart)

This example uses `dart:io`, with no package. The `baseUri` ends with `/`, for example
`https://api.example.com/`.

```dart
import 'dart:convert';
import 'dart:io';

class Assignment {
  Assignment.fromJson(Map<String, dynamic> json)
      : experiment = json['experiment'] as String,
        variant = json['variant'] as String,
        payload = json['payload'],
        reason = json['reason'] as String,
        deduplicationKey = json['deduplicationKey'] as String;

  final String experiment;
  final String variant;
  final Object? payload; // the decoded JSON payload, or null
  final String reason; // 'assigned' or 'forced'
  final String deduplicationKey;
}

class ExperimentClient {
  ExperimentClient(this.baseUri, this.sendExposure);

  final Uri baseUri;
  final void Function(Assignment assignment) sendExposure;
  final HttpClient _http = HttpClient();
  final Set<String> _sent = {};
  String? _etag;
  List<Assignment> _assignments = [];

  /// Call at start, when the app comes to the foreground, and after sign-in.
  Future<void> refresh(String token, String appVersion) async {
    try {
      final request = await _http.getUrl(baseUri.resolve('experiments/assignments'));
      request.headers
        ..set(HttpHeaders.authorizationHeader, 'Bearer $token')
        ..set('X-Client-Platform', Platform.isIOS ? 'ios' : 'android')
        ..set('X-Client-Version', appVersion);
      if (_etag != null) {
        request.headers.set(HttpHeaders.ifNoneMatchHeader, _etag!);
      }

      final response = await request.close();
      final body = await response.transform(utf8.decoder).join();
      if (response.statusCode != HttpStatus.ok) {
        return; // 304 or an error: keep the assignments that you have.
      }

      final list = (jsonDecode(body) as Map<String, dynamic>)['assignments'] as List<dynamic>;
      _assignments = [for (final item in list) Assignment.fromJson(item as Map<String, dynamic>)];
      _etag = response.headers.value(HttpHeaders.etagHeader);
    } on IOException {
      return; // No network: keep the assignments that you have.
    }
  }

  /// The assignment of an experiment, or null: then show the default experience.
  Assignment? assignmentFor(String experiment) {
    for (final assignment in _assignments) {
      if (assignment.experiment == experiment) {
        return assignment;
      }
    }
    return null;
  }

  /// Call when the user sees the variant. Sends one exposure for each deduplication key.
  void exposed(Assignment assignment) {
    if (_sent.add(assignment.deduplicationKey)) {
      sendExposure(assignment);
    }
  }

  /// Call at sign-out and when another user signs in.
  void clear() {
    _etag = null;
    _assignments = [];
  }
}
```

An Android app in Kotlin does the same steps with its HTTP client: send `If-None-Match`, keep the
assignments on `304`, and send one exposure for each deduplication key.

## Checklist

- [ ] The client calls `GET /experiments/assignments`, not one call for each experiment.
- [ ] The client sends `If-None-Match` and keeps the assignments on `304` and on an error.
- [ ] An experiment that is not in the list shows the default experience.
- [ ] The exposure goes out when the user sees the variant, the same way for each variant.
- [ ] The exposure has the `deduplicationKey` as the idempotency key, and the `reason`.
- [ ] The analysis removes `forced` exposures.
- [ ] The client clears the assignments at sign-out.
