# Browser Vendor Extensions

Browsers add commands, events and fields of their own to WebDriver BiDi, under a vendor prefix such as `goog:` or `moz:`. They are not part of the specification, exist in one browser only, and can change with any browser release.

The `WebDriverBiDi.Chromium` package supports those of Chromium-based browsers:

| Package | Module | Protocol extension |
|---------|--------|--------------------|
| `WebDriverBiDi.Chromium` | `CdpModule` | `goog:cdp`: the Chrome DevTools Protocol in Chrome, Edge and other Chromium-based browsers |
| `WebDriverBiDi.Chromium` | `ChromiumBrowsingContextModule` | `goog:browsingContext.getAccessibilityTree`: the accessibility tree of a page |

```bash
dotnet add package WebDriverBiDi.Chromium
```

Prefer a standard module where one does what you need: it works in every browser that implements the specification.

## Creating a Module

`BiDiDriver` has no property for these modules, so construct the ones you need, before calling `StartAsync`. A constructor registers the module's events and JSON metadata, and throws `InvalidOperationException` once the driver has started:

[!code-csharp[Create Vendor Modules](../../code/modules/VendorExtensionsSamples.cs#CreateVendorModules)]

Create one of each per driver. A second `CdpModule` throws `ArgumentException`, because the first has already registered the events. To get a module back from the driver later, register it with `driver.RegisterModule(cdp)` and call `driver.GetModule<CdpModule>(CdpModule.CdpModuleName)`.

The modules work with native AOT and need no further setup.

## Chrome DevTools Protocol

`CdpModule`, in the `WebDriverBiDi.Chromium.Cdp` namespace, sends Chrome DevTools Protocol (CDP) commands and receives CDP events over the WebDriver BiDi connection you already have. You do not need Chrome's own CDP endpoint, which `BiDiDriver` cannot use (see [Browser Setup](../browser-setup.md)).

### Sending Commands

`GetSessionAsync` returns the ID of a browsing context's CDP session. Set it as the command's `SessionId` to address that page; without it, the command goes to the browser, which is what methods such as `Browser.getVersion` expect.

[!code-csharp[Send CDP Command](../../code/modules/VendorExtensionsSamples.cs#SendCdpCommand)]

CDP parameters and results are dictionaries, because the library does not model CDP itself. The [CDP reference](https://chromedevtools.github.io/devtools-protocol/) documents each method's.

`ResolveRealmAsync` converts a WebDriver BiDi realm ID to the CDP execution context ID that methods such as `Runtime.evaluate` take as `contextId`.

### Receiving Events

Every CDP event arrives through `OnEventReceived`, with the CDP name in `CdpEventName`. Two things must happen before the browser sends any: a subscription to `goog:cdp.<CDP event name>`, or to `goog:cdp` for all of them, and, for most domains, that domain's `enable` command.

[!code-csharp[Receive CDP Events](../../code/modules/VendorExtensionsSamples.cs#ReceiveCdpEvents)]

## Reading the Accessibility Tree

`ChromiumBrowsingContextModule`, in the `WebDriverBiDi.Chromium.BrowsingContext` namespace, gets the accessibility tree of a page in a Chromium-based browser, which is what a screen reader sees:

[!code-csharp[Get Accessibility Tree](../../code/modules/VendorExtensionsSamples.cs#GetAccessibilityTree)]

Pass a top-level browsing context. The tree leaves out the documents of its frames. To use a node with a standard command, create a `SharedReference` from its `SharedId`, which is `null` for a node that does not come from an element or other DOM node.

To find elements by role or name, prefer the standard `AccessibilityLocator`, which works in other browsers too.

## Vendor Fields on Standard Commands

Browsers also add fields to standard commands, results and events. The package gives the most useful ones properties, which appear on the standard type once you import the namespace:

| Type | Properties | Namespace |
|------|------------|-----------|
| `CreateUserContextCommandParameters` | `ProxyServer`, `ProxyBypassList` | `WebDriverBiDi.Chromium.Browser` |
| `RequestData` | `PostData`, `HasPostData`, `ResourceType` | `WebDriverBiDi.Chromium.Network` |
| `Cookie` | `Priority`, `SourceScheme`, `SourcePort`, `IsSession` | `WebDriverBiDi.Chromium.Network` |
| `PartialCookie` | `Priority`, `SourceScheme`, `SourcePort`, `Url` | `WebDriverBiDi.Chromium.Storage` |

A property that you read is `null` if the browser did not send the field, or sent a value the package does not know. Setting one to `null` stops it from being sent. You do not need to create a module to use these properties.

They are C# extension properties, which need C# 14 or later, the default for projects that target .NET 10 or later. The properties only read and write the object's `AdditionalData`, so with an earlier version, use that directly. The API reference lists each property as a `get_` method and, if you can set it, a `set_` method.

Use `AdditionalData` for every other vendor field too:

[!code-csharp[Vendor Fields in AdditionalData](../../code/modules/VendorExtensionsSamples.cs#VendorFieldsInAdditionalData)]

See [API Design](../advanced/api-design.md) for where extension data is captured.

## Next Steps

- [Custom Modules](../advanced/custom-modules.md): Adding a module for an extension this package does not support
- [Session Module](session.md): Subscribing to events
- [API Reference](../../api/index.md): Complete API documentation
