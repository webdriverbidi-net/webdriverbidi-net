# Session Module

The Session module manages the WebDriver BiDi session and event subscriptions.

## Overview

The Session module provides:

- Creating new BiDi sessions
- Session status checking
- Event subscription management
- Session capability negotiation

## Accessing the Module

[!code-csharp[Accessing Module](../../code/modules/SessionModuleSamples.cs#AccessingModule)]

## Timeout and Cancellation

All commands in this module accept optional `timeoutOverride` and `CancellationToken` parameters. Use `timeoutOverride` to set a per-command timeout (defaults to `BiDiDriver.DefaultCommandTimeout` when omitted). Use `CancellationToken` for cooperative cancellation. See the [API Design Guide](../advanced/api-design.md#timeout-and-cancellation) for details and examples.

## Creating a New Session

Use `NewSessionAsync` to create a WebDriver BiDi session when the endpoint you connected to has none yet: Firefox launched with `--remote-debugging-port` (`ws://localhost:PORT/session`), or a BiDi-over-CDP mapper. Do **not** call it on the `webSocketUrl` returned by a classic new-session request to chromedriver, msedgedriver, geckodriver or Selenium — that session already exists, and the call fails. See [Browser Setup](../browser-setup.md).

### Create New Session

Call `NewSessionAsync` after `StartAsync` when the browser requires explicit session creation:

[!code-csharp[New Session](../../code/modules/SessionModuleSamples.cs#NewSession)]

The result provides `SessionId` and `Capabilities` (browser name, version, platform, and other negotiated capabilities).

### Create Session with Capability Requests

Use `NewCommandParameters.Capabilities` to request specific session capabilities. Set `AlwaysMatch` for required capabilities or add capabilities to `FirstMatch` for a list of capability sets (the first matching set is used):

[!code-csharp[New Session With Capabilities](../../code/modules/SessionModuleSamples.cs#NewSessionWithCapabilities)]

Supported capability requests include `BrowserName`, `BrowserVersion`, `PlatformName`, `AcceptInsecureCerts`, `Proxy`, and `UnhandledPromptBehavior`. See `CapabilityRequest` and `CapabilitiesRequest` in the API reference for the full set.

## Session Status

### Check Session Status

[!code-csharp[Check Session Status](../../code/modules/SessionModuleSamples.cs#CheckSessionStatus)]

## Event Subscription

### Subscribe to Events

Prefer the `EventName` property from observable events to avoid typos:

[!code-csharp[Subscribe Multiple Events](../../code/events-observables/SubscribeSamples.cs#SubscribeMultipleEvents)]

### Subscribe with Context Filter

[!code-csharp[Subscription with Context](../../code/events-observables/SubscribeSamples.cs#SubscriptionwithContext)]

### Unsubscribe by ID

[!code-csharp[Unsubscribe by ID](../../code/events-observables/SubscribeSamples.cs#UnsubscribebyID)]

### Unsubscribe by Event Names

[!code-csharp[Unsubscribe by Event Names](../../code/events-observables/SubscribeSamples.cs#UnsubscribebyEventNames)]

Unsubscribing by event name cancels only global subscriptions. Cancel a subscription limited to browsing contexts or user contexts by its ID; the browser rejects an event name that has no global subscription with an `invalid argument` error.

## Ending a Session

`EndAsync` ends the current session. The remote end removes the session, replies, and then cleans up
session-scoped state: it closes the WebSocket connections, discards per-user-context overrides and
blocked-request state, removes network data collectors, and stops screencasts. Whether the browser or
its windows close as well is implementation-specific; use `Browser.CloseAsync` to terminate the browser. The
`EndCommandParameters` argument is optional; call `EndAsync()` with no arguments to end the session with
default parameters. Ending the session is distinct from calling `BiDiDriver.StopAsync`, which closes the
local transport connection without issuing a `session.end` command.

Firefox refuses both `EndAsync` and `Browser.CloseAsync` in a session created through geckodriver. End such a
session with geckodriver's own `DELETE /session/<sessionId>` request; see [Browser Setup](../browser-setup.md#through-geckodriver).

## Best Practices

1. **Subscribe early**: Subscribe to events before triggering actions that produce them
2. **Track subscription IDs**: Store IDs if you need to unsubscribe later
3. **Use context filtering**: Limit events to specific contexts when possible
4. **Clean up subscriptions**: Unsubscribe when events are no longer needed

## Error Handling

Commands in this module throw `WebDriverBiDiCommandException` when the browser returns a protocol error response (for example, when `SubscribeAsync` is called with an unrecognized event name), and `WebDriverBiDiTimeoutException` when a command exceeds its timeout. See the [Error Handling guide](../advanced/error-handling.md) for full details on exception types, `TransportErrorBehavior` options, and recommended catch patterns.

## Next Steps

- [Events and Observables](../events-observables.md): Comprehensive event guide
- [Core Concepts](../core-concepts.md): Understanding subscriptions

