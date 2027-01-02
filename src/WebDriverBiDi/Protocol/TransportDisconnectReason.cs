// <copyright file="TransportDisconnectReason.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

/// <summary>
/// Enumerated value describing what ended the session of a <see cref="Transport"/>. If several causes coincide, it is the
/// one that began the ending.
/// </summary>
public enum TransportDisconnectReason
{
    /// <summary>
    /// The session was ended by <see cref="Transport.DisconnectAsync"/> or <see cref="BiDiDriver.StopAsync"/>.
    /// </summary>
    Stopped,

    /// <summary>
    /// The session was ended by disposing the transport or its driver.
    /// </summary>
    Disposed,

    /// <summary>
    /// The connection was lost: the remote end closed it, it failed, or something other than the transport stopped it.
    /// </summary>
    ConnectionLost,

    /// <summary>
    /// A command found an error whose behavior is <see cref="TransportErrorBehavior.Terminate"/>.
    /// </summary>
    Terminated,
}
