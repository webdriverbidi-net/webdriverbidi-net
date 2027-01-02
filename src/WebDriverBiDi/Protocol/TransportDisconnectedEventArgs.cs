// <copyright file="TransportDisconnectedEventArgs.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

/// <summary>
/// Object containing event data for the event raised when the session of a <see cref="Transport"/> is over.
/// </summary>
public record TransportDisconnectedEventArgs : WebDriverBiDiEventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TransportDisconnectedEventArgs" /> class.
    /// </summary>
    /// <param name="reason">What ended the session.</param>
    public TransportDisconnectedEventArgs(TransportDisconnectReason reason)
    {
        this.Reason = reason;
    }

    /// <summary>
    /// Gets what ended the session.
    /// </summary>
    public TransportDisconnectReason Reason { get; }
}
