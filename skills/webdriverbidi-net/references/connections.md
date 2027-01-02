# Connections and Transports

## Getting a BiDi Endpoint

`BiDiDriver.StartAsync` connects to a WebSocket URL that speaks WebDriver BiDi.

- **Firefox** speaks BiDi natively. Start it with `--remote-debugging-port=9222` and connect to `ws://localhost:9222/session`, then call `Session.NewSessionAsync`.
- **Chrome and Edge** do not speak BiDi on `--remote-debugging-port`: that port serves the Chrome DevTools Protocol (CDP), and a driver connected to its `/devtools/` URL opens the socket and then fails on its first command. Use chromedriver or msedgedriver: create a classic session with the capability `"webSocketUrl": true` (`POST http://localhost:9515/session`), and connect to the `webSocketUrl` in the response. That session already exists, so do not call `NewSessionAsync`; end it with `Session.EndAsync()` or the driver's `DELETE /session/<id>`.
- **geckodriver** does not speak BiDi on its own port. Create a classic session with `webSocketUrl: true` (`POST http://localhost:4444/session`; launch options go in `moz:firefoxOptions`), connect to the `webSocketUrl` in the response, and do not call `NewSessionAsync`. End it with geckodriver's `DELETE /session/<id>`: Firefox refuses `Session.EndAsync` and `Browser.CloseAsync` in such a session.
- **Selenium Grid and Selenium** can create the session and report `webSocketUrl` the same way.

A connection that is refused is retried every 500 milliseconds until the connection's startup timeout, 10 seconds by default, and then `StartAsync` throws `WebDriverBiDiTimeoutException`.

## Transports

`BiDiDriver` sends commands through a `Transport`, which uses a `Connection`: `WebSocketConnection` by default, or `PipeConnection` for a Chromium browser launched with `--remote-debugging-pipe`. The pipe carries CDP, so it needs a `Transport` that installs a BiDi-over-CDP mapper, as `ChromiumTransport` in Dramaturge.Browsers does. Pass a custom transport to the constructor: `new BiDiDriver(timeout, transport)`.

`driver.TransportConfiguration` holds the error behaviors (`EventHandlerExceptionBehavior`, `ProtocolErrorBehavior`, `UnknownMessageBehavior`, `UnexpectedErrorBehavior`) and the log level of the driver's own diagnostics (`LogLevel`).

## Lifecycle

1. Create the `BiDiDriver`.
2. Register custom modules, events, and JSON type resolvers (only before `StartAsync`).
3. Add observers.
4. `StartAsync(url)`.
5. `NewSessionAsync` if the endpoint has no session.
6. `Session.SubscribeAsync` for the events observed.
7. Commands.
8. `StopAsync()`, then dispose (`await using` does it).

A driver serves one session: after it ends, `StartAsync()` throws, so create a new driver to connect again and repeat the steps above. Only a start that fails before the connection opens can be retried on the same driver. When the browser closes the connection, as when it exits, commands not yet answered fail with `WebDriverBiDiConnectionException`, `IsStarted` becomes false, and `driver.OnConnectionLost` is raised (not by `StopAsync`). `driver.OnTransportDisconnected` is raised once at the end of every session, with its `Reason`. Nothing waits for the handlers of either, so they can stop or dispose the driver; to reconnect, stop and dispose the old driver, then create and start a new one. More: https://webdriverbidi-net.github.io/webdriverbidi-net/articles/browser-setup.html and https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/connection-management.html
