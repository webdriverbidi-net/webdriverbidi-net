// <copyright file="EventDeliveryKind.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Internal;

/// <summary>
/// Describes why an event is being delivered to its observers, which decides how a failure of one is reported.
/// </summary>
internal enum EventDeliveryKind
{
    /// <summary>
    /// The event is not a diagnostic event.
    /// </summary>
    Ordinary,

    /// <summary>
    /// The event is a diagnostic event: a log message, or a report that an event handler failed.
    /// </summary>
    Diagnostic,

    /// <summary>
    /// The event is a diagnostic event that tells of the failure of another diagnostic event's handler.
    /// </summary>
    DiagnosticHandlerFailure,
}
