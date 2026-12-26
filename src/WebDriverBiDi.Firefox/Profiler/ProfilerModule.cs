// <copyright file="ProfilerModule.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Profiler;

/// <summary>
/// The moz:profiler module contains commands for recording performance profiles in Firefox.
/// </summary>
/// <remarks>
/// This module is an extension of Firefox and not part of the WebDriver BiDi specification, so the driver does
/// not create it. Construct it before starting the driver, because its constructor registers the JSON
/// metadata of its types.
/// </remarks>
public sealed class ProfilerModule : Module
{
    /// <summary>
    /// The name of the moz:profiler module.
    /// </summary>
    public const string ProfilerModuleName = "moz:profiler";

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfilerModule"/> class.
    /// </summary>
    /// <param name="driver">The <see cref="IBiDiModuleHost"/> used in the module commands and events.</param>
    public ProfilerModule(IBiDiModuleHost driver)
        : base(driver)
    {
        driver.RegisterTypeInfoResolver(FirefoxJsonSerializerContext.Default);
    }

    /// <summary>
    /// Gets the module name.
    /// </summary>
    public override string ModuleName => ProfilerModuleName;

    /// <summary>
    /// Gets whether the profiler is recording.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command. If omitted, default parameters are used.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the command including whether the profiler is recording.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<IsActiveCommandResult> IsActiveAsync(IsActiveCommandParameters? commandParameters = null, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters ?? new(), timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Starts recording a profile. Fails if the profiler is already recording.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the asynchronous operation.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<StartCommandResult> StartAsync(StartCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Stops recording and, unless told to discard it, saves the profile to a file in the downloads directory of Firefox.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command. If omitted, default parameters are used.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the command including the path of the saved profile.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<StopCommandResult> StopAsync(StopCommandParameters? commandParameters = null, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters ?? new(), timeoutOverride, cancellationToken);
    }
}
