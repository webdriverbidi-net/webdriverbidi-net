// <copyright file="ChromiumBrowsingContextModule.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.BrowsingContext;

/// <summary>
/// The commands that Chromium adds to the browsingContext module of the WebDriver BiDi protocol.
/// </summary>
/// <remarks>
/// This module is an extension of Chromium and not part of the WebDriver BiDi specification, so the driver does
/// not create it. Construct it before starting the driver, because its constructor registers the JSON
/// metadata of its types.
/// </remarks>
public sealed class ChromiumBrowsingContextModule : Module
{
    /// <summary>
    /// The name of the goog:browsingContext module.
    /// </summary>
    public const string ChromiumBrowsingContextModuleName = "goog:browsingContext";

    /// <summary>
    /// Initializes a new instance of the <see cref="ChromiumBrowsingContextModule"/> class.
    /// </summary>
    /// <param name="driver">The <see cref="IBiDiModuleHost"/> used in the module commands and events.</param>
    public ChromiumBrowsingContextModule(IBiDiModuleHost driver)
        : base(driver)
    {
        driver.RegisterTypeInfoResolver(ChromiumJsonSerializerContext.Default);
    }

    /// <summary>
    /// Gets the module name.
    /// </summary>
    public override string ModuleName => ChromiumBrowsingContextModuleName;

    /// <summary>
    /// Gets the accessibility tree of the active document of a top-level browsing context. The tree leaves out the
    /// documents of child browsing contexts.
    /// </summary>
    /// <remarks>
    /// As of December 2026, the stable chromedriver, version 159, does not support this command yet and rejects it as
    /// unknown. chromium-bidi, which chromedriver contains, has it in version 160.
    /// </remarks>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the command including the root of the tree.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<GetAccessibilityTreeCommandResult> GetAccessibilityTreeAsync(GetAccessibilityTreeCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }
}
