// <copyright file="DebuggingModule.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

/// <summary>
/// The moz:debugging module contains commands and events for debugging scripts in Firefox.
/// </summary>
/// <remarks>
/// <para>
/// This module is an extension of Firefox and not part of the WebDriver BiDi specification, so the driver does
/// not create it. Construct it before starting the driver, because its constructor registers its events and the JSON
/// metadata of its types.
/// </para>
/// <para>
/// Enable the debugger with <see cref="SetDebuggerEnabledAsync"/> first; until then, Firefox rejects the commands that
/// need it. While a script is paused, a command that waits for it, such as the script.evaluate command that called it,
/// does not complete.
/// </para>
/// </remarks>
public sealed class DebuggingModule : Module
{
    /// <summary>
    /// The name of the moz:debugging module.
    /// </summary>
    public const string DebuggingModuleName = "moz:debugging";

    private const string PausedEventName = $"{DebuggingModuleName}.paused";
    private const string ResumedEventName = $"{DebuggingModuleName}.resumed";

    private readonly ObservableEventSource<PausedEventArgs> pausedEventSource = new(PausedEventName);
    private readonly ObservableEventSource<ResumedEventArgs> resumedEventSource = new(ResumedEventName);

    /// <summary>
    /// Initializes a new instance of the <see cref="DebuggingModule"/> class.
    /// </summary>
    /// <param name="driver">The <see cref="IBiDiModuleHost"/> used in the module commands and events.</param>
    public DebuggingModule(IBiDiModuleHost driver)
        : base(driver)
    {
        driver.RegisterTypeInfoResolver(FirefoxJsonSerializerContext.Default);
        this.RegisterObservableEvent(this.pausedEventSource);
        this.RegisterObservableEvent(this.resumedEventSource);
    }

    /// <summary>
    /// Gets an observable event that notifies when the debugger pauses a script.
    /// </summary>
    [ObservableEventName(PausedEventName)]
    public ObservableEvent<PausedEventArgs> OnPaused => this.pausedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a paused script resumes, including for a step.
    /// </summary>
    [ObservableEventName(ResumedEventName)]
    public ObservableEvent<ResumedEventArgs> OnResumed => this.resumedEventSource.Event;

    /// <summary>
    /// Gets the module name.
    /// </summary>
    public override string ModuleName => DebuggingModuleName;

    /// <summary>
    /// Gets the source of a script loaded in a browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the command including the source of the script.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<GetScriptSourceCommandResult> GetScriptSourceAsync(GetScriptSourceCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Lists the scripts loaded in a browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the command including the URLs of the scripts.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<ListScriptsCommandResult> ListScriptsAsync(ListScriptsCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Removes a breakpoint.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the asynchronous operation.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<RemoveBreakpointCommandResult> RemoveBreakpointAsync(RemoveBreakpointCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Resumes a paused script. Does nothing if no script is paused.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the asynchronous operation.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<ResumeCommandResult> ResumeAsync(ResumeCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Sets a breakpoint, which applies to scripts already loaded and to those loaded later.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the command including the ID of the breakpoint.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<SetBreakpointCommandResult> SetBreakpointAsync(SetBreakpointCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Sets whether the debugger is enabled.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the asynchronous operation.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<SetDebuggerEnabledCommandResult> SetDebuggerEnabledAsync(SetDebuggerEnabledCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Steps a paused script into the function call at its current location.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the asynchronous operation.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<StepIntoCommandResult> StepIntoAsync(StepIntoCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Steps a paused script out of its current function.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the asynchronous operation.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<StepOutCommandResult> StepOutAsync(StepOutCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Steps a paused script over its current statement.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>A Task containing the result of the asynchronous operation.</returns>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../../WebDriverBiDi/ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<StepOverCommandResult> StepOverAsync(StepOverCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }
}
