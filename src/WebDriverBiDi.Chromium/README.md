# WebDriverBiDi.Chromium

The extensions that Chrome, Edge and other Chromium-based browsers add to the WebDriver BiDi protocol, for the [WebDriverBiDi](https://www.nuget.org/packages/WebDriverBiDi) .NET client library.

- `CdpModule` sends Chrome DevTools Protocol (CDP) commands and receives CDP events over the WebDriver BiDi connection you already have.
- `ChromiumBrowsingContextModule` gets the accessibility tree of a page. As of December 2026, the stable chromedriver (version 159) does not support this yet; chromium-bidi 160 does.
- Extension properties on the standard types give access to Chromium's own fields of requests, cookies and user contexts, in C# 14 and later.
- Works on .NET Standard 2.0, .NET 10 and later, and with native AOT.

These extensions are not part of the WebDriver BiDi specification, work in Chromium-based browsers only, and can change with any browser release.

## Installation

```bash
dotnet add package WebDriverBiDi.Chromium
```

## Quick Start

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#ChromiumQuickStart -->
```csharp
using WebDriverBiDi;
using WebDriverBiDi.Chromium.Cdp;

await using BiDiDriver driver = new(TimeSpan.FromSeconds(30));
CdpModule cdp = new(driver); // Before StartAsync
await driver.StartAsync(webSocketUrl); // The URL of a session, as chromedriver reports it

SendCommandCommandResult version = await cdp.SendCommandAsync(
    new SendCommandCommandParameters("Browser.getVersion"));
Console.WriteLine(version.Result["product"]);
```

Construct the module before starting the driver; its constructor throws once the driver has started.

## Events

Set `SessionId` to address a page rather than the browser. With a connected driver:

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#ChromiumEvents -->
```csharp
using WebDriverBiDi.Chromium.Cdp;
using WebDriverBiDi.Session;

GetSessionCommandResult session = await cdp.GetSessionAsync(new GetSessionCommandParameters(contextId));

cdp.OnEventReceived.AddObserver(e => Console.WriteLine(e.CdpEventName));
await driver.Session.SubscribeAsync(new SubscribeCommandParameters("goog:cdp.Network.requestWillBeSent"));

// The browser sends the events of most CDP domains only once the domain is enabled.
await cdp.SendCommandAsync(new SendCommandCommandParameters("Network.enable") { SessionId = session.SessionId });
```

## Documentation

The [Browser Vendor Extensions guide](https://webdriverbidi-net.github.io/webdriverbidi-net/articles/modules/vendor-extensions.html) covers the package in more detail, and the [API reference](https://webdriverbidi-net.github.io/webdriverbidi-net/api/index.html) lists every member.
