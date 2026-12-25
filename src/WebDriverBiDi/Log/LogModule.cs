// <copyright file="LogModule.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Log;

/// <summary>
/// The Log module contains the events raised when entries are added to the browser's log.
/// </summary>
public sealed class LogModule : Module
{
    /// <summary>
    /// The name of the log module.
    /// </summary>
    public const string LogModuleName = "log";

    private const string EntryAddedEventName = $"{LogModuleName}.entryAdded";

    private readonly ObservableEventSource<EntryAddedEventArgs> entryAddedEventSource = new(EntryAddedEventName);

    /// <summary>
    /// Initializes a new instance of the <see cref="LogModule"/> class.
    /// </summary>
    /// <param name="driver">The <see cref="IBiDiModuleHost"/> used in the module commands and events.</param>
    public LogModule(IBiDiModuleHost driver)
        : base(driver)
    {
        this.RegisterObservableEvent<LogEntry, EntryAddedEventArgs>(this.entryAddedEventSource, entry => new EntryAddedEventArgs(entry));
    }

    /// <summary>
    /// Gets an observable event that notifies when an entry is added to the log.
    /// </summary>
    [ObservableEventName(EntryAddedEventName)]
    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded => this.entryAddedEventSource.Event;

    /// <summary>
    /// Gets the module name.
    /// </summary>
    public override string ModuleName => LogModuleName;
}
