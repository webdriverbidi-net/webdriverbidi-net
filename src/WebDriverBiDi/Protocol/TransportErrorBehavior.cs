// <copyright file="TransportErrorBehavior.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

/// <summary>
/// The enumerated value specifying what the <see cref="Transport"/> should do upon encountering an error
/// that no command call can report: a message it cannot process, an error response not caused by a command,
/// or an unhandled exception in an event handler.
/// </summary>
public enum TransportErrorBehavior
{
    /// <summary>
    /// Neither collect nor throw errors. An ignored error is logged on <see cref="Transport.OnLogMessage"/> at
    /// <see cref="WebDriverBiDiLogLevel.Warn"/> when it occurs. It is also reported as described for each error
    /// behavior property of <see cref="Transport"/>: on the corresponding observable event where there is one, and by
    /// <see cref="WebDriverBiDiEventSource"/>.
    /// </summary>
    Ignore,

    /// <summary>
    /// Collect errors as they occur and throw an exception upon termination of the <see cref="Transport"/>.
    /// </summary>
    Collect,

    /// <summary>
    /// Terminates the <see cref="Transport"/> connection at the next command sent, which disconnects and
    /// throws the error from that call. Until then the connection stays open and events go on being dispatched.
    /// </summary>
    Terminate,
}
