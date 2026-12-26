# WebDriverBiDi.NET Documentation

Welcome to the official documentation for **WebDriverBiDi.NET**, a comprehensive .NET client library for the WebDriver BiDi protocol.

## What is WebDriverBiDi.NET?

WebDriverBiDi.NET is a low-level .NET implementation of the [W3C WebDriver BiDi protocol specification](https://w3c.github.io/webdriver-bidi/). It provides a robust foundation for browser automation by enabling bidirectional communication between your .NET application and web browsers.

The library targets .NET Standard 2.0 for broad compatibility across .NET Framework, .NET Core, and modern .NET versions, and additionally ships .NET 10 and .NET 11 assemblies. Those modern targets are the ones marked AOT-compatible; see [AOT Compatibility](articles/advanced/aot-compatibility.md).

## Key Features

- **Full Protocol Support**: Complete implementation of the WebDriver BiDi protocol specification
- **Extended Modules**: Support for additional W3C specifications including:
  - [Permissions API](https://www.w3.org/TR/permissions/)
  - [Web Bluetooth](https://webbluetoothcg.github.io/web-bluetooth/)
  - [Navigation Speculation (Prefetch)](https://wicg.github.io/nav-speculation/prefetch.html)
  - [User Agent Client Hints](https://wicg.github.io/ua-client-hints/)
  - [Digital Credentials](https://www.w3.org/TR/digital-credentials/)
- **Event-Driven Architecture**: Asynchronous event handling for browser events
- **Type-Safe API**: Strongly-typed commands and responses with full IntelliSense support
- **JSON Serialization**: Built on System.Text.Json for efficient communication
- **Flexible Transport**: Support for WebSocket and Pipe connections for different deployment scenarios
- **Extensible Design**: Module-based architecture allows for custom extensions

## What Can You Do?

WebDriverBiDi.NET enables sophisticated browser automation scenarios:

- 📝 **Console Logging**: Capture JavaScript console messages and errors
- 🌐 **Network Monitoring**: Intercept and modify network requests and responses
- 🖱️ **User Interactions**: Simulate mouse, keyboard, and touch inputs
- 📜 **Script Execution**: Execute JavaScript with full access to page context
- 🔄 **Navigation Events**: Track page loads, redirects, and navigation lifecycle
- 🎭 **Preload Scripts**: Inject JavaScript before any page scripts execute
- 🔐 **Permissions Control**: Manage browser permissions programmatically
- 💾 **Storage Management**: Interact with cookies

## Quick Example

[!code-csharp[Quick Example](code/IndexSamples.cs#QuickExample)]

## Documentation Structure

### Getting Started
- [Installation and Setup](articles/getting-started.md)
- [Your First WebDriverBiDi Application](articles/first-application.md)
- [Browser Setup Guide](articles/browser-setup.md)
- [Quick Reference](articles/quick-reference.md): a cheat sheet of the most-used commands
- [Using with Coding Agents](articles/coding-agents.md)

### Core Concepts
- [Understanding the Architecture](articles/architecture.md)
- [Modules and Commands](articles/core-concepts.md)
- [Events and Observables](articles/events-observables.md)
- [Working with Remote Values](articles/remote-values.md)
- [Common Pitfalls](articles/common-pitfalls.md)
- [Protocol Reference](articles/protocol-reference.md): every specification method and the API that sends it

### Module Guides
- [Browser Module](articles/modules/browser.md)
- [Browsing Context Module](articles/modules/browsing-context.md)
- [Script Module](articles/modules/script.md)
- [Network Module](articles/modules/network.md)
- [Input Module](articles/modules/input.md)
- [Log Module](articles/modules/log.md)
- [Session Module](articles/modules/session.md)
- [Storage Module](articles/modules/storage.md)
- [Emulation Module](articles/modules/emulation.md)
- [Permissions Module](articles/modules/permissions.md)
- [Bluetooth Module](articles/modules/bluetooth.md)
- [WebExtension Module](articles/modules/webextension.md)
- [Speculation Module](articles/modules/speculation.md)
- [User Agent Client Hints Module](articles/modules/user-agent-client-hints.md)
- [Digital Credentials Module](articles/modules/digital-credentials.md)
- [Browser Vendor Extensions](articles/modules/vendor-extensions.md)
- [Additional Modules](articles/modules/additional-modules.md)

### Examples and Tutorials
- [Common Scenarios](articles/examples/common-scenarios.md)
- [Form Submission](articles/examples/form-submission.md)
- [Network Interception](articles/examples/network-interception.md)
- [Console Monitoring](articles/examples/console-monitoring.md)
- [Preload Scripts](articles/examples/preload-scripts.md)

### Advanced Topics
- [Roslyn Analyzers](articles/advanced/analyzers.md)
- [Observability](articles/advanced/observability.md)
- [Structured Logging (WebDriverBiDi.Logging)](articles/advanced/webdriverbidi-logging.md)
- [Conveniences (WebDriverBiDi.Extensions)](articles/advanced/webdriverbidi-extensions.md)
- [API Design Guide](articles/advanced/api-design.md)
- [Error Handling](articles/advanced/error-handling.md)
- [Performance Considerations](articles/advanced/performance.md)
- [Connection Management](articles/advanced/connection-management.md)
- [Custom Modules](articles/advanced/custom-modules.md)
- [AOT Compatibility](articles/advanced/aot-compatibility.md)

### API Reference
- [Browse the complete API documentation](api/index.md)

## Important Notes

### What This Library Is NOT

- **Not a high-level automation framework**: WebDriverBiDi.NET is a protocol implementation, not a complete automation framework like Selenium, Puppeteer, or Playwright. It is the foundation of one: [Dramaturge](https://www.nuget.org/packages/Dramaturge) builds automatic waiting, locators, and assertions on it.
- **No browser management**: The `WebDriverBiDi` package does not launch browsers or manage profiles; you start the browser with WebDriver BiDi enabled and connect to it (see the [Browser Setup Guide](articles/browser-setup.md)). The [Dramaturge.Browsers](https://www.nuget.org/packages/Dramaturge.Browsers) package downloads, launches, and connects to Chrome, Firefox, Edge, and Safari.
- **Protocol-level API**: The API closely follows the protocol specification, which may require more code for common tasks compared to higher-level frameworks.

### Design Principles

- **Immutable Responses**: Objects received from the browser are immutable; their properties cannot be modified
- **Mutable Commands**: Command parameter objects have settable properties to configure the command before sending
- **Async by Design**: All operations are asynchronous and return `Task` or `Task<T>`

## Meet Winston 🐺

<img src="images/winston.png" alt="Winston, the WebDriver BiDi Wolf" class="mascot-image">

Our friendly mascot Winston, the WebDriver BiDi wolf, is here to guide you on your browser automation journey! Learn about his passion for open web standards and bidirectional communication by reading [Winston's story](winston.md).

<br clear="left">

## Getting Help

- **GitHub Issues**: Report bugs or request features at [github.com/webdriverbidi-net/webdriverbidi-net](https://github.com/webdriverbidi-net/webdriverbidi-net)
- **Protocol Specification**: Refer to the [W3C WebDriver BiDi specification](https://w3c.github.io/webdriver-bidi/)

## Next Steps

1. [Install the library and set up your development environment](articles/getting-started.md)
2. [Understand the core concepts](articles/core-concepts.md)
3. [Explore the module guides](articles/modules/browser.md)
4. [Try the example scenarios](articles/examples/common-scenarios.md)

---

**License**: MIT License  
**Package**: Available on [NuGet](https://www.nuget.org/packages/WebDriverBiDi)
