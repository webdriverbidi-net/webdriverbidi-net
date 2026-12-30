# Network Module

The Network module provides comprehensive control over HTTP/HTTPS traffic, including monitoring requests and responses, intercepting network calls, and capturing response bodies.

## Overview

The Network module enables you to:

- Monitor all network requests and responses
- Intercept requests before they're sent
- Modify or block network traffic
- Capture request and response bodies
- Handle authentication challenges
- Track network errors

## Accessing the Module

[!code-csharp[Accessing Module](../../code/modules/NetworkModuleSamples.cs#AccessingModule)]

## Timeout and Cancellation

All commands in this module accept optional `timeoutOverride` and `CancellationToken` parameters. Use `timeoutOverride` to set a per-command timeout (defaults to `BiDiDriver.DefaultCommandTimeout` when omitted). Use `CancellationToken` for cooperative cancellation. See the [API Design Guide](../advanced/api-design.md#timeout-and-cancellation) for details and examples.

## Monitoring Network Traffic

### Basic Response Monitoring

[!code-csharp[Basic Response Monitoring](../../code/modules/NetworkModuleSamples.cs#BasicResponseMonitoring)]

### Monitor Request Details

[!code-csharp[Monitor Request Details](../../code/modules/NetworkModuleSamples.cs#MonitorRequestDetails)]

### Filter by Content Type

[!code-csharp[Filter by Content Type](../../code/modules/NetworkModuleSamples.cs#FilterbyContentType)]

### Filter by URL Pattern

[!code-csharp[Filter by URL Pattern](../../code/modules/NetworkModuleSamples.cs#FilterbyURLPattern)]

## Network Events

### BeforeRequestSent

Fired when a request is about to be sent:

[!code-csharp[BeforeRequestSent](../../code/modules/NetworkModuleSamples.cs#BeforeRequestSent)]

### ResponseStarted

Fired when response headers are received:

[!code-csharp[ResponseStarted](../../code/modules/NetworkModuleSamples.cs#ResponseStarted)]

### ResponseCompleted

Fired when response is fully received:

[!code-csharp[ResponseCompleted](../../code/modules/NetworkModuleSamples.cs#ResponseCompleted)]

### FetchError

Fired when a network error occurs:

[!code-csharp[FetchError](../../code/modules/NetworkModuleSamples.cs#FetchError)]

### AuthRequired

Fired when a server asks for authentication. To answer with credentials, block the request with an intercept for the
`InterceptPhase.AuthRequired` phase:

[!code-csharp[AuthRequired](../../code/modules/NetworkModuleSamples.cs#AuthRequired)]

To answer without credentials, use `ContinueWithAuthNoCredentialsCommandParameters`.
`ContinueWithAuthNoCredentialsAction.Cancel` declines the challenge, and `Default` leaves it to the browser, which
does what it would have done without the intercept:

[!code-csharp[Decline Authentication](../../code/modules/NetworkModuleSamples.cs#DeclineAuthentication)]

## Intercepting Network Traffic

Network interception allows you to block, modify, or replace network requests.

An intercept blocks requests only for a session that is subscribed to the event for the intercept's phase, such as
`network.beforeRequestSent`. A blocked request waits until it is continued, failed or answered, so a handler must
release every request for which `IsBlocked` is `true`. The shorter samples below show only the handler or the intercept.

### Add Intercept

[!code-csharp[Add Intercept](../../code/modules/NetworkModuleSamples.cs#AddIntercept)]

### Intercept Specific URLs

URL patterns are not wildcard or glob expressions. A `UrlPatternPattern` compares each part it sets (protocol, host name, port, path, query) for equality with the same part of the request URL, and a part it leaves unset matches anything. A `UrlPatternString` is a complete URL and matches only that URL. In either form the characters `(`, `)`, `*`, `{` and `}` are reserved: the remote end rejects a pattern containing one with an invalid argument error unless it is escaped with a backslash (`\`). To intercept a kind of resource, such as images, intercept without a pattern and check the request's `Destination` in the handler.

[!code-csharp[Intercept Specific URLs](../../code/modules/NetworkModuleSamples.cs#InterceptSpecificURLs)]

### Block Requests

[!code-csharp[Block Requests](../../code/modules/NetworkModuleSamples.cs#BlockRequests)]

### Continue Requests

[!code-csharp[Continue Request](../../code/modules/NetworkModuleSamples.cs#ContinueRequest)]

### Provide Custom Response

[!code-csharp[Provide Custom Response](../../code/modules/NetworkModuleSamples.cs#ProvideCustomResponse)]

### Continue Responses

`ContinueResponseAsync` continues a response that the browser has intercepted after it was received
from the server but before it is presented to the browser, optionally overriding the status code,
reason phrase, headers, cookies, or authentication credentials first. It complements
`ProvideResponseAsync` (which supplies a complete response) and `ContinueRequestAsync` (which continues
a paused request before it is sent).

### Remove Intercept

[!code-csharp[Remove Intercept](../../code/modules/NetworkModuleSamples.cs#RemoveIntercept)]

## Capturing Response Bodies

To capture response bodies, you must set up a data collector.

### Create Data Collector

[!code-csharp[Create Data Collector](../../code/modules/NetworkModuleSamples.cs#CreateDataCollector)]

### Get Response Body

[!code-csharp[Get Response Body](../../code/modules/NetworkModuleSamples.cs#GetResponseBody)]

### Release Response Body Data (DisownDataAsync)

Use `DisownDataAsync` to release response-body data held by a data collector when you no longer need it. This frees memory without retrieving the data first. Construct `DisownDataCommandParameters` with the collector ID, request ID, and data type:

[!code-csharp[Disown Data](../../code/modules/NetworkModuleSamples.cs#DisownData)]

Alternatively, you can set `DisownCollectedData = true` when calling `GetDataAsync` to release the data immediately after retrieval. Disowning requires `CollectorId` to name the collector the data is removed from; without it the command is rejected with `invalid argument`.

### Remove Data Collector

[!code-csharp[Remove Data Collector](../../code/modules/NetworkModuleSamples.cs#RemoveDataCollector)]

## Request/Response Headers

### Reading Headers

[!code-csharp[Reading Headers](../../code/modules/NetworkModuleSamples.cs#ReadingHeaders)]

### Setting Custom Headers

The intercept-based approach adds or modifies headers for individual requests as they are intercepted. Use this when you need per-request control, conditional header injection, or to modify existing headers:

[!code-csharp[Setting Custom Headers](../../code/modules/NetworkModuleSamples.cs#SettingCustomHeaders)]

### Setting Global Extra Headers

Use `SetExtraHeadersAsync` to add headers to *every* request without intercepting traffic. This is simpler and more efficient when you need the same headers (e.g., `Authorization`, `X-API-Key`) on all requests. No intercept setup is required.

[!code-csharp[Set Global Extra Headers](../../code/modules/NetworkModuleSamples.cs#SetGlobalExtraHeaders)]

### Clear Extra Headers

To remove the session-wide (unscoped) extra headers, use `SetExtraHeadersCommandParameters.ResetExtraHeaders`.
Headers set for specific browsing contexts or user contexts are stored separately and are not affected;
clear them by sending an empty `Headers` list with the same `BrowsingContextIds` or `UserContextIds` populated:

[!code-csharp[Clear Extra Headers](../../code/modules/NetworkModuleSamples.cs#ClearExtraHeaders)]

## Cache Behavior

Use `SetCacheBehaviorAsync` to control whether the browser uses its cache for network requests. This is useful when testing to ensure fresh data (bypass cache) or to restore normal caching behavior.

### Bypass Cache

[!code-csharp[Bypass Cache](../../code/modules/NetworkModuleSamples.cs#BypassCache)]

### Restore Default Cache Behavior

[!code-csharp[Restore Default Cache Behavior](../../code/modules/NetworkModuleSamples.cs#RestoreDefaultCacheBehavior)]

## Cookies (Storage Module)

Cookie commands belong to the **Storage** module (`driver.Storage`), not the Network module. They are shown here because network testing frequently involves setting up or inspecting cookies; see the [Storage Module](storage.md) guide for full coverage.

### Add Cookie

[!code-csharp[Add Cookie](../../code/modules/NetworkModuleSamples.cs#AddCookie)]

### Get Cookies

[!code-csharp[Get Cookies](../../code/modules/NetworkModuleSamples.cs#GetCookies)]

## Capturing Traffic

The events, intercepts, and data collectors above are the building blocks for recording traffic. [Dramaturge](https://www.nuget.org/packages/Dramaturge) puts them together in `NetworkTrafficMonitor`, which records each request with its response and bodies and writes the result as a HAR file.

## Timing Information

[!code-csharp[Timing Information](../../code/modules/NetworkModuleSamples.cs#TimingInformation)]

## Common Patterns

### Pattern 1: Collect All Requests

[!code-csharp[Collect All Requests](../../code/modules/NetworkModuleSamples.cs#CollectAllRequests)]

### Pattern 2: Block Ad Domains

[!code-csharp[Block Ad Domains](../../code/modules/NetworkModuleSamples.cs#BlockAdDomains)]

### Pattern 3: Mock API Responses

[!code-csharp[Mock API Responses](../../code/modules/NetworkModuleSamples.cs#MockAPIResponses)]

### Pattern 4: Capture Complete HTTP Transaction

[!code-csharp[Capture Complete HTTP Transaction](../../code/modules/NetworkModuleSamples.cs#CaptureCompleteHTTPTransaction)]

`HttpTransaction` is a small holder type the pattern declares:

[!code-csharp[HttpTransaction](../../code/modules/NetworkModuleSamples.cs#HttpTransactionClass)]

## Best Practices

1. **Use data collectors wisely**: They consume memory; remove when done
2. **Run async handlers**: Network event handlers often need to call commands
3. **Filter events**: Don't process every request if you only need specific ones
4. **Clean up intercepts**: Remove intercepts when no longer needed
5. **Handle errors**: Network operations can fail; use try-catch
6. **Consider timing**: Some network events happen very quickly

## Troubleshooting

### Events Not Firing

- Ensure you've subscribed to events through Session module
- Check that navigation has actually started
- Verify URL patterns in intercepts are correct

### Missing Response Bodies

- Data collector must be added before navigation
- Ensure `MaxEncodedDataSize` is large enough: it limits the size of each body the collector keeps, and a larger body is not collected
- Check that `DisownCollectedData` is set appropriately

### Intercepts Not Working

- Verify intercept was added before navigation
- Subscribe to the event for the intercept's phase, such as `network.beforeRequestSent`; without the subscription, requests are not blocked
- Check URL patterns match the requests
- Ensure `IsBlocked` is true in event handler

## Next Steps

- [Examples: Network Interception](../examples/network-interception.md): Complete examples
- [Examples: Network Monitoring](../examples/common-scenarios.md): Practical scenarios
- [Storage Module](storage.md): Working with cookies
- [API Reference](../../api/index.md): Complete API documentation

## API Reference

See the [API documentation](../../api/index.md) for complete details on all classes and methods in the Network module.

