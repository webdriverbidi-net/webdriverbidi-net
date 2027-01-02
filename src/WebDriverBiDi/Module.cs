// <copyright file="Module.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

/// <summary>
/// Base class representing a module in the WebDriver BiDi protocol.
/// </summary>
public abstract class Module
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Module"/> class.
    /// </summary>
    /// <param name="driver">The driver used for communication by the module.</param>
    protected Module(IBiDiModuleHost driver)
    {
        this.Driver = driver;
    }

    /// <summary>
    /// Gets the module name.
    /// </summary>
    public abstract string ModuleName { get; }

    /// <summary>
    /// Gets the driver used for communication by the module.
    /// </summary>
    protected IBiDiModuleHost Driver { get; }

    /// <summary>
    /// Registers an event so that when it is received, the deserialized data is forwarded
    /// directly to the observers of the given <see cref="ObservableEventSource{T}"/>. Use this overload when the
    /// deserialized type <typeparamref name="T"/> is the same as the event args type.
    /// </summary>
    /// <typeparam name="T">The type of event args, which must also be the deserialized event data type.</typeparam>
    /// <param name="eventSource">The <see cref="ObservableEventSource{T}"/> to notify when the event is received.</param>
    protected void RegisterObservableEvent<T>(ObservableEventSource<T> eventSource)
        where T : WebDriverBiDiEventArgs
    {
        this.ConfigureEventSource(eventSource);

        Task EventInvoker(EventInfo<T> eventData)
        {
            T eventArgs = eventData.ToEventArgs<T>();
            return eventSource.NotifyObserversAsync(eventArgs);
        }

        this.Driver.RegisterEvent<T>(eventSource.Event.EventName, EventInvoker);
    }

    /// <summary>
    /// Registers an event so that when it is received, the deserialized data is converted
    /// using the provided factory and forwarded to the observers of the given <see cref="ObservableEventSource{TEventArgs}"/>.
    /// Use this overload when the deserialized type <typeparamref name="T"/> differs from the
    /// event args type <typeparamref name="TEventArgs"/>.
    /// </summary>
    /// <typeparam name="T">The deserialized event data type.</typeparam>
    /// <typeparam name="TEventArgs">The event args type to produce and forward.</typeparam>
    /// <param name="eventSource">The <see cref="ObservableEventSource{TEventArgs}"/> to notify when the event is received.</param>
    /// <param name="eventArgsConverter">A function that creates a <typeparamref name="TEventArgs"/> from the deserialized data.</param>
    protected void RegisterObservableEvent<T, TEventArgs>(ObservableEventSource<TEventArgs> eventSource, Func<T, TEventArgs> eventArgsConverter)
        where TEventArgs : WebDriverBiDiEventArgs
    {
        this.ConfigureEventSource(eventSource);

        Task EventInvoker(EventInfo<T> eventData)
        {
            TEventArgs eventArgs = eventData.ToEventArgs(eventArgsConverter);
            return eventSource.NotifyObserversAsync(eventArgs);
        }

        this.Driver.RegisterEvent<T>(eventSource.Event.EventName, EventInvoker);
    }

    /// <summary>
    /// Registers every event whose name begins with a prefix, so that when one is received, the deserialized
    /// data is forwarded directly to the observers of the given <see cref="ObservableEventSource{T}"/>.
    /// </summary>
    /// <typeparam name="T">The type of event args, which must also be the deserialized event data type.</typeparam>
    /// <param name="eventNamePrefix">The prefix of the names of the events, which must end in a period.</param>
    /// <param name="eventSource">The <see cref="ObservableEventSource{T}"/> to notify when an event is received.</param>
    protected void RegisterObservableEventPrefix<T>(string eventNamePrefix, ObservableEventSource<T> eventSource)
        where T : WebDriverBiDiEventArgs
    {
        this.ConfigureEventSource(eventSource);

        Task EventInvoker(EventInfo<T> eventData)
        {
            T eventArgs = eventData.ToEventArgs<T>();
            return eventSource.NotifyObserversAsync(eventArgs);
        }

        this.Driver.RegisterEventPrefix<T>(eventNamePrefix, EventInvoker);
    }

    private void ConfigureEventSource<T>(ObservableEventSource<T> eventSource)
        where T : WebDriverBiDiEventArgs
    {
        if (this.Driver is IEventObserverErrorReporter observerErrorReporter)
        {
            eventSource.SetObserverErrorReporter(observerErrorReporter.EventObserverErrorReporter);
        }

        if (this.Driver is IMessageProcessingMonitor monitor)
        {
            eventSource.Event.IsProcessingGivenUp = () => monitor.IsProcessingGivenUp;
            eventSource.Event.EndWith(monitor.MessageEventsEndedToken);
        }
    }
}
