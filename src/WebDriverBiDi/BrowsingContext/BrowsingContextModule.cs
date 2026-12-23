// <copyright file="BrowsingContextModule.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.BrowsingContext;

/// <summary>
/// The BrowsingContext module contains commands and events relating to browsing contexts.
/// </summary>
public sealed class BrowsingContextModule : Module
{
    /// <summary>
    /// The name of the browsingContext module.
    /// </summary>
    public const string BrowsingContextModuleName = "browsingContext";

    private const string ContextCreatedEventName = $"{BrowsingContextModuleName}.contextCreated";
    private const string ContextDestroyedEventName = $"{BrowsingContextModuleName}.contextDestroyed";
    private const string NavigationStartedEventName = $"{BrowsingContextModuleName}.navigationStarted";
    private const string FragmentNavigatedEventName = $"{BrowsingContextModuleName}.fragmentNavigated";
    private const string DomContentLoadedEventName = $"{BrowsingContextModuleName}.domContentLoaded";
    private const string LoadEventName = $"{BrowsingContextModuleName}.load";
    private const string DownloadWillBeginEventName = $"{BrowsingContextModuleName}.downloadWillBegin";
    private const string DownloadEndEventName = $"{BrowsingContextModuleName}.downloadEnd";
    private const string NavigationAbortedEventName = $"{BrowsingContextModuleName}.navigationAborted";
    private const string NavigationCommittedEventName = $"{BrowsingContextModuleName}.navigationCommitted";
    private const string NavigationFailedEventName = $"{BrowsingContextModuleName}.navigationFailed";
    private const string HistoryUpdatedEventName = $"{BrowsingContextModuleName}.historyUpdated";
    private const string UserPromptClosedEventName = $"{BrowsingContextModuleName}.userPromptClosed";
    private const string UserPromptOpenedEventName = $"{BrowsingContextModuleName}.userPromptOpened";

    private readonly ObservableEventSource<ContextCreatedEventArgs> contextCreatedEventSource = new(ContextCreatedEventName);
    private readonly ObservableEventSource<ContextDestroyedEventArgs> contextDestroyedEventSource = new(ContextDestroyedEventName);
    private readonly ObservableEventSource<NavigationEventArgs> navigationStartedEventSource = new(NavigationStartedEventName);
    private readonly ObservableEventSource<NavigationEventArgs> fragmentNavigatedEventSource = new(FragmentNavigatedEventName);
    private readonly ObservableEventSource<NavigationEventArgs> domContentLoadedEventSource = new(DomContentLoadedEventName);
    private readonly ObservableEventSource<NavigationEventArgs> loadEventSource = new(LoadEventName);
    private readonly ObservableEventSource<NavigationEventArgs> navigationAbortedEventSource = new(NavigationAbortedEventName);
    private readonly ObservableEventSource<NavigationEventArgs> navigationCommittedEventSource = new(NavigationCommittedEventName);
    private readonly ObservableEventSource<NavigationEventArgs> navigationFailedEventSource = new(NavigationFailedEventName);
    private readonly ObservableEventSource<DownloadWillBeginEventArgs> downloadWillBeginEventSource = new(DownloadWillBeginEventName);
    private readonly ObservableEventSource<DownloadEndEventArgs> downloadEndEventSource = new(DownloadEndEventName);
    private readonly ObservableEventSource<HistoryUpdatedEventArgs> historyUpdatedEventSource = new(HistoryUpdatedEventName);
    private readonly ObservableEventSource<UserPromptClosedEventArgs> userPromptClosedEventSource = new(UserPromptClosedEventName);
    private readonly ObservableEventSource<UserPromptOpenedEventArgs> userPromptOpenedEventSource = new(UserPromptOpenedEventName);

    /// <summary>
    /// Initializes a new instance of the <see cref="BrowsingContextModule"/> class.
    /// </summary>
    /// <param name="driver">The <see cref="IBiDiModuleHost"/> used in the module commands and events.</param>
    public BrowsingContextModule(IBiDiModuleHost driver)
        : base(driver)
    {
        this.RegisterObservableEvent<ContextCreatedEventData, ContextCreatedEventArgs>(this.contextCreatedEventSource, info => new ContextCreatedEventArgs(info));
        this.RegisterObservableEvent<BrowsingContextInfo, ContextDestroyedEventArgs>(this.contextDestroyedEventSource, info => new ContextDestroyedEventArgs(info));
        this.RegisterObservableEvent(this.navigationStartedEventSource);
        this.RegisterObservableEvent(this.fragmentNavigatedEventSource);
        this.RegisterObservableEvent(this.domContentLoadedEventSource);
        this.RegisterObservableEvent(this.loadEventSource);
        this.RegisterObservableEvent(this.downloadWillBeginEventSource);
        this.RegisterObservableEvent(this.downloadEndEventSource);
        this.RegisterObservableEvent(this.navigationAbortedEventSource);
        this.RegisterObservableEvent(this.navigationCommittedEventSource);
        this.RegisterObservableEvent(this.navigationFailedEventSource);
        this.RegisterObservableEvent(this.historyUpdatedEventSource);
        this.RegisterObservableEvent(this.userPromptClosedEventSource);
        this.RegisterObservableEvent(this.userPromptOpenedEventSource);
    }

    /// <summary>
    /// Gets an observable event that notifies when a browsing context is created.
    /// </summary>
    [ObservableEventName(ContextCreatedEventName)]
    public ObservableEvent<ContextCreatedEventArgs> OnContextCreated => this.contextCreatedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a browsing context is destroyed.
    /// </summary>
    [ObservableEventName(ContextDestroyedEventName)]
    public ObservableEvent<ContextDestroyedEventArgs> OnContextDestroyed => this.contextDestroyedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a browsing context navigation is started.
    /// </summary>
    [ObservableEventName(NavigationStartedEventName)]
    public ObservableEvent<NavigationEventArgs> OnNavigationStarted => this.navigationStartedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a browsing context fragment is navigated.
    /// </summary>
    [ObservableEventName(FragmentNavigatedEventName)]
    public ObservableEvent<NavigationEventArgs> OnFragmentNavigated => this.fragmentNavigatedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when the DOM content in a browsing context is loaded.
    /// </summary>
    [ObservableEventName(DomContentLoadedEventName)]
    public ObservableEvent<NavigationEventArgs> OnDomContentLoaded => this.domContentLoadedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a download in a browsing context is about to begin.
    /// </summary>
    [ObservableEventName(DownloadWillBeginEventName)]
    public ObservableEvent<DownloadWillBeginEventArgs> OnDownloadWillBegin => this.downloadWillBeginEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a download has ended.
    /// </summary>
    [ObservableEventName(DownloadEndEventName)]
    public ObservableEvent<DownloadEndEventArgs> OnDownloadEnd => this.downloadEndEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when the content in a browsing context is loaded.
    /// </summary>
    [ObservableEventName(LoadEventName)]
    public ObservableEvent<NavigationEventArgs> OnLoad => this.loadEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a browsing context navigation is aborted.
    /// </summary>
    [ObservableEventName(NavigationAbortedEventName)]
    public ObservableEvent<NavigationEventArgs> OnNavigationAborted => this.navigationAbortedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a browsing context navigation is committed.
    /// </summary>
    [ObservableEventName(NavigationCommittedEventName)]
    public ObservableEvent<NavigationEventArgs> OnNavigationCommitted => this.navigationCommittedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a browsing context navigation fails.
    /// </summary>
    [ObservableEventName(NavigationFailedEventName)]
    public ObservableEvent<NavigationEventArgs> OnNavigationFailed => this.navigationFailedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when the browser history is updated.
    /// </summary>
    [ObservableEventName(HistoryUpdatedEventName)]
    public ObservableEvent<HistoryUpdatedEventArgs> OnHistoryUpdated => this.historyUpdatedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a user prompt is opened.
    /// </summary>
    [ObservableEventName(UserPromptOpenedEventName)]
    public ObservableEvent<UserPromptOpenedEventArgs> OnUserPromptOpened => this.userPromptOpenedEventSource.Event;

    /// <summary>
    /// Gets an observable event that notifies when a user prompt is closed.
    /// </summary>
    [ObservableEventName(UserPromptClosedEventName)]
    public ObservableEvent<UserPromptClosedEventArgs> OnUserPromptClosed => this.userPromptClosedEventSource.Event;

    /// <summary>
    /// Gets the module name.
    /// </summary>
    public override string ModuleName => BrowsingContextModuleName;

    /// <summary>
    /// Activates a browsing context by bringing it to the foreground.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>An empty command result.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<ActivateCommandResult> ActivateAsync(ActivateCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Captures a screenshot of the current page in the browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command containing a base64-encoded screenshot.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<CaptureScreenshotCommandResult> CaptureScreenshotAsync(CaptureScreenshotCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Closes the browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>An empty command result.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<CloseCommandResult> CloseAsync(CloseCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Creates a new browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command including the ID of the new context.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<CreateCommandResult> CreateAsync(CreateCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Gets a tree of browsing contexts associated with a specified context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command. If omitted, or if <see langword="null"/>, the command is sent with default parameters.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The tree of associated browsing contexts.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<GetTreeCommandResult> GetTreeAsync(GetTreeCommandParameters? commandParameters = null, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters ?? new(), timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Handles a user prompt.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>An empty command result.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<HandleUserPromptCommandResult> HandleUserPromptAsync(HandleUserPromptCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Locates nodes within a browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command containing the located nodes, if any.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<LocateNodesCommandResult> LocateNodesAsync(LocateNodesCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Navigates a browsing context to a new URL.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<NavigateCommandResult> NavigateAsync(NavigateCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Prints a PDF of the current page in the browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command containing a base64-encoded PDF of the current page.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<PrintCommandResult> PrintAsync(PrintCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Reloads the current document of a browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<ReloadCommandResult> ReloadAsync(ReloadCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Sets whether to bypass content security policies (CSP) for a browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<SetBypassCSPCommandResult> SetBypassCSPAsync(SetBypassCSPCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Sets the viewport of a browsing context to the specified dimensions.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<SetViewportCommandResult> SetViewportAsync(SetViewportCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Starts capture of a screencast for a browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<StartScreencastCommandResult> StartScreencastAsync(StartScreencastCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Stops capture of a screencast for a browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<StopScreencastCommandResult> StopScreencastAsync(StopScreencastCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }

    /// <summary>
    /// Traverses the history entries of a specific browsing context.
    /// </summary>
    /// <param name="commandParameters">The parameters for the command.</param>
    /// <param name="timeoutOverride">The timeout override to use for the command. If omitted, the value of <see cref="BiDiDriver.DefaultCommandTimeout"/> is used.</param>
    /// <param name="cancellationToken">A cancellation token used to propagate notification that the operation should be canceled. Omitting this argument is the equivalent of using <see cref="CancellationToken.None"/>.</param>
    /// <returns>The result of the command.</returns>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/required-parameters/*"/>
    /// <include file="../ModuleCommandExceptions.xml" path="exceptions/command/*"/>
    public Task<TraverseHistoryCommandResult> TraverseHistoryAsync(TraverseHistoryCommandParameters commandParameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
    {
        return this.Driver.ExecuteCommandAsync(commandParameters, timeoutOverride, cancellationToken);
    }
}
