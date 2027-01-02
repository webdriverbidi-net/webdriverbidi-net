// <copyright file="ITransportConfiguration.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

/// <summary>
/// Interface for the settings of a <see cref="Transport"/> that a consumer may tune. It is implemented
/// by <see cref="Transport"/> and reached from <see cref="BiDiDriver.TransportConfiguration"/>, so that a
/// driver created with the parameterless constructor can be tuned without constructing a transport by hand.
/// </summary>
/// <remarks>
/// <para>
/// This interface is deliberately narrower than <see cref="Transport"/> itself. The transport's
/// lifecycle and messaging operations — connecting, disconnecting, sending a command, registering an
/// event message — are driven by the <see cref="BiDiDriver"/> that owns the transport, which enforces the
/// registration-timing rules around them. Handing those out alongside the settings would let a caller
/// step around the driver, so only the settings appear here.
/// </para>
/// <para>
/// This interface is not intended to be implemented by users of this library. It is exposed publicly to
/// allow for testing and to allow users to implement their own transport classes if they choose.
/// </para>
/// </remarks>
public interface ITransportConfiguration
{
    /// <summary>
    /// Gets or sets the minimum <see cref="WebDriverBiDiLogLevel"/> at which log messages are raised on
    /// <see cref="BiDiDriver.OnLogMessage"/>. Defaults to <see cref="WebDriverBiDiLogLevel.Info"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is one setting for the whole pipeline: the driver, its <see cref="Transport"/> and the
    /// transport's <see cref="Connection"/> all read and write the same value, so a message from any of
    /// the three is subject to it.
    /// </para>
    /// <para>
    /// The default excludes <see cref="WebDriverBiDiLogLevel.Debug"/> and
    /// <see cref="WebDriverBiDiLogLevel.Trace"/>. Set it to <see cref="WebDriverBiDiLogLevel.Debug"/> for
    /// a message per command sent and answered and per event received, or to
    /// <see cref="WebDriverBiDiLogLevel.Trace"/> to also receive every message exchanged with the
    /// remote end, which is how protocol traffic is inspected.
    /// Trace is not the default because composing those messages decodes each payload into a string.
    /// <see cref="WebDriverBiDiLogLevel.Off"/> suppresses every message.
    /// </para>
    /// <para>
    /// This governs only <see cref="BiDiDriver.OnLogMessage"/>. The <see cref="WebDriverBiDiEventSource"/>
    /// diagnostic events are independent, and are filtered by whatever enables the event source.
    /// </para>
    /// </remarks>
    WebDriverBiDiLogLevel LogLevel { get; set; }

    /// <summary>
    /// Gets or sets a value indicating the behavior for handling exceptions thrown by event handlers.
    /// Defaults to <see cref="TransportErrorBehavior.Ignore"/>, meaning that such an exception is neither
    /// collected nor thrown from a later call, and does not stop the driver processing messages from the
    /// transport; it is logged on <see cref="BiDiDriver.OnLogMessage"/> at <see cref="WebDriverBiDiLogLevel.Warn"/>.
    /// Whatever the behavior, it is raised on <see cref="BiDiDriver.OnEventHandlerErrorOccurred"/> and as the
    /// <c>EventHandlerError</c> event of <see cref="WebDriverBiDiEventSource"/>.
    /// </summary>
    /// <remarks>
    /// Exceptions from handlers registered with
    /// <see cref="ObservableEventHandlerOptions.RunHandlerAsynchronously"/> participate in this behavior
    /// when they are not already owned by task capture. If the caller captures handler tasks using
    /// <see cref="EventObserver{T}.WaitForCapturedTasksAsync"/>,
    /// <see cref="EventObserver{T}.WaitForCapturedTasksCompleteAsync"/>, or
    /// <see cref="EventObserver{T}.TakeCapturedTasks"/>, those task exceptions remain owned by the caller
    /// rather than being surfaced again through the transport error pipeline. When several handlers fail in
    /// one <see cref="EventObserver{T}.WaitForCapturedTasksCompleteAsync"/> call, the caller owns only the
    /// failure that call throws, and the others are subject to this behavior. What decides that ownership
    /// is whether a capture session was active when the handler ran, not when its task faulted: a task
    /// that is <em>already</em> faulted by the time the handler returns it — one from
    /// <see cref="System.Threading.Tasks.Task.FromException(System.Exception)"/>, say, or from an
    /// <c>async</c> handler that throws before its first <c>await</c> — is captured like any other, and
    /// its failure belongs to the caller in the same way. So does a handler that throws <em>before returning
    /// a task at all</em>, which is treated as having returned a faulted task. A synchronously-run handler's
    /// exception is never thrown at the code raising the event either: it is reported, and governed by this
    /// property. The failure of a handler of <see cref="BiDiDriver.OnLogMessage"/> or
    /// <see cref="BiDiDriver.OnEventHandlerErrorOccurred"/> is neither logged nor raised to that same handler.
    /// </remarks>
    TransportErrorBehavior EventHandlerExceptionBehavior { get; set; }

    /// <summary>
    /// Gets or sets a value indicating the behavior for handling a protocol error: a message recognized as
    /// an error response or as a registered event whose payload cannot be deserialized, or an unexpected
    /// failure while processing an incoming message. An error response whose ID matches a pending command
    /// fails that command instead, and a message that cannot be parsed as JSON is an unknown message.
    /// Defaults to <see cref="TransportErrorBehavior.Ignore"/>, meaning that the error is neither collected
    /// nor thrown from a later call, and does not stop the driver processing messages from the transport;
    /// that it was ignored is logged on <see cref="BiDiDriver.OnLogMessage"/> at <see cref="WebDriverBiDiLogLevel.Warn"/>.
    /// Whatever the behavior, the error itself is logged at <see cref="WebDriverBiDiLogLevel.Error"/>
    /// and, for a payload that cannot be deserialized, raised as the <c>ProtocolError</c> event of
    /// <see cref="WebDriverBiDiEventSource"/>. No observable event is raised for it.
    /// </summary>
    TransportErrorBehavior ProtocolErrorBehavior { get; set; }

    /// <summary>
    /// Gets or sets a value indicating the behavior for handling an unknown message: a message that cannot be
    /// parsed as JSON, or one that is not a command response, an error response, or a registered event, such
    /// as a response for a command ID that was never issued or an event whose name is not registered.
    /// Defaults to <see cref="TransportErrorBehavior.Ignore"/>, meaning that the error is neither collected
    /// nor thrown from a later call, and does not stop the driver processing messages from the transport; it
    /// is logged on <see cref="BiDiDriver.OnLogMessage"/> at <see cref="WebDriverBiDiLogLevel.Warn"/>. Whatever
    /// the behavior, it is raised on <see cref="BiDiDriver.OnUnknownMessageReceived"/> and as the
    /// <c>UnknownMessageReceived</c> event of <see cref="WebDriverBiDiEventSource"/>, and a message that
    /// cannot be parsed is also written to <see cref="BiDiDriver.OnLogMessage"/> at <see cref="WebDriverBiDiLogLevel.Error"/>.
    /// A response that arrives for a command after that command has timed out or been canceled is not
    /// an unknown message; it is logged and discarded without affecting this behavior.
    /// </summary>
    TransportErrorBehavior UnknownMessageBehavior { get; set; }

    /// <summary>
    /// Gets or sets a value indicating the behavior for handling exceptions when an unexpected error is
    /// encountered, such as an error response received with no corresponding command. Defaults to
    /// <see cref="TransportErrorBehavior.Ignore"/>, meaning that the error is neither collected nor thrown
    /// from a later call, and does not stop the driver processing messages from the transport; it is logged
    /// on <see cref="BiDiDriver.OnLogMessage"/> at <see cref="WebDriverBiDiLogLevel.Warn"/>. Whatever the behavior,
    /// it is raised on <see cref="BiDiDriver.OnUnexpectedErrorReceived"/>.
    /// An error response that arrives for a command after that command has timed out or been canceled is
    /// not an unexpected error; it is logged and discarded without affecting this behavior.
    /// </summary>
    TransportErrorBehavior UnexpectedErrorBehavior { get; set; }

    /// <summary>
    /// Gets or sets how long the ending of the session waits for the messages already received to be processed. The default
    /// is 10 seconds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// When this time has passed, the handler that is still running is left to finish, the observers not yet called for its
    /// message are not called, and the messages behind it are discarded. Both are logged at
    /// <see cref="WebDriverBiDiLogLevel.Warn"/>. Nothing is processed once the session is over.
    /// </para>
    /// <para>
    /// Stopping and disposal then wait for at most one more such period for the occurrences of
    /// <see cref="BiDiDriver.OnLogMessage"/> and <see cref="BiDiDriver.OnEventHandlerErrorOccurred"/> raised so far to be
    /// delivered. What is left then is still delivered in the background.
    /// </para>
    /// <para>
    /// The connection is stopped before these waits, for at most two <see cref="Connection.ShutdownTimeout"/> periods, so the
    /// whole ending takes at most about 40 seconds at the default settings. <see cref="TimeSpan.Zero"/> does not wait, and
    /// <see cref="Timeout.InfiniteTimeSpan"/> waits without a limit.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the value is negative (other than <see cref="Timeout.InfiniteTimeSpan"/>) or exceeds
    /// the maximum timer duration supported by the runtime.
    /// </exception>
    TimeSpan ShutdownTimeout { get; set; }

    /// <summary>
    /// Gets or sets the number of most recent command cancellations within which a canceled command is
    /// remembered, so that a response arriving for it later is recognized and discarded. The default is
    /// <see cref="PendingCommandCollection.DefaultMaxTrackedCanceledCommands"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A command that times out, or is canceled, may still be answered by the remote end. A response for a
    /// command still remembered is discarded quietly; a response for one that has been forgotten, because
    /// this many further commands were canceled after it, is treated as an unknown message or an unexpected
    /// error, as <see cref="UnknownMessageBehavior"/> and <see cref="UnexpectedErrorBehavior"/> direct.
    /// Raise the value if a session cancels many commands whose responses may arrive long afterwards. A value
    /// of zero disables the tracking.
    /// </para>
    /// <para>
    /// The value takes effect when the driver starts, and does not change a session in progress.
    /// </para>
    /// </remarks>
    uint MaxTrackedCanceledCommands { get; set; }
}
