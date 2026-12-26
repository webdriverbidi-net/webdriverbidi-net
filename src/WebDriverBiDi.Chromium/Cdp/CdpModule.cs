// <copyright file="CdpModule.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Cdp;

/// <summary>
/// The goog:cdp module gives access to the Chrome DevTools Protocol (CDP) in Chromium-based browsers.
/// </summary>
/// <remarks>
/// This module is an extension of Chromium and not part of the WebDriver BiDi specification, so the driver does
/// not create it. Construct it before starting the driver, because its constructor registers an event and the JSON
/// metadata of its types.
/// </remarks>
public sealed class CdpModule : Module
{
    /// <summary>
    /// The name of the goog:cdp module.
    /// </summary>
    public const string CdpModuleName = "goog:cdp";

    private const string EventReceivedEventNamePrefix = $"{CdpModuleName}.";

    private readonly ObservableEventSource<CdpEventReceivedEventArgs> eventReceivedEventSource = new(CdpModuleName);

    /// <summary>
    /// Initializes a new instance of the <see cref="CdpModule"/> class.
    /// </summary>
    /// <param name="driver">The <see cref="IBiDiModuleHost"/> used in the module commands and events.</param>
    public CdpModule(IBiDiModuleHost driver)
        : base(driver)
    {
        driver.RegisterTypeInfoResolver(ChromiumJsonSerializerContext.Default);
        this.RegisterObservableEventPrefix(EventReceivedEventNamePrefix, this.eventReceivedEventSource);
    }

    /// <summary>
    /// Gets an observable event that notifies when any CDP event is received.
    /// </summary>
    /// <remarks>
    /// Subscribing to this event's name (<c>goog:cdp</c>) subscribes to every CDP event. To receive only some,
    /// subscribe to their names instead, such as <c>goog:cdp.Network.requestWillBeSent</c>. The browser sends the
    /// events of a CDP domain only once that domain is enabled.
    /// </remarks>
    [ObservableEventName(CdpModuleName)]
    public ObservableEvent<CdpEventReceivedEventArgs> OnEventReceived => this.eventReceivedEventSource.Event;

    /// <summary>
    /// Gets the module name.
    /// </summary>
    public override string ModuleName => CdpModuleName;

    /// <summary>
    /// Gets the ID of the default CDP session of a browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the command including the ID of the CDP session.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<GetSessionCommandResult> GetSessionAsync(GetSessionCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Gets the ID of the CDP execution context that corresponds to a script realm.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the command including the ID of the execution context.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<ResolveRealmCommandResult> ResolveRealmAsync(ResolveRealmCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Sends a CDP command to the browser.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the command including the result of the CDP command.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<SendCommandCommandResult> SendCommandAsync(SendCommandCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }
}
