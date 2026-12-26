// <copyright file="FirefoxWebExtensionModule.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.WebExtension;

/// <summary>
/// The commands that Firefox adds to the webExtension module of the WebDriver BiDi protocol.
/// </summary>
/// <remarks>
/// This module is an extension of Firefox and not part of the WebDriver BiDi specification, so the driver does
/// not create it. Construct it before starting the driver, because its constructor registers the JSON
/// metadata of its types.
/// </remarks>
public sealed class FirefoxWebExtensionModule : Module
{
    /// <summary>
    /// The name of the module. It is not <c>webExtension</c>, so that the module can be registered beside the driver's own.
    /// </summary>
    public const string FirefoxWebExtensionModuleName = "webExtension.moz";

    /// <summary>
    /// Initializes a new instance of the <see cref="FirefoxWebExtensionModule"/> class.
    /// </summary>
    /// <param name="driver">The <see cref="IBiDiModuleHost"/> used in the module commands and events.</param>
    public FirefoxWebExtensionModule(IBiDiModuleHost driver)
        : base(driver)
    {
        driver.RegisterTypeInfoResolver(FirefoxJsonSerializerContext.Default);
    }

    /// <summary>
    /// Gets the module name.
    /// </summary>
    public override string ModuleName => FirefoxWebExtensionModuleName;

    /// <summary>
    /// Lists the installed web extensions. Firefox leaves hidden extensions out.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command. If omitted, default parameters are used.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the command including the list of extensions.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<ListExtensionsCommandResult> ListExtensionsAsync(ListExtensionsCommandParameters? commandParameters = null, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters ?? new(), timeoutOverride, cancellationToken);
    }
}
