// <copyright file="ScopeVariable.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;
using WebDriverBiDi.Script;

/// <summary>
/// A variable of a scope of a script paused by the debugger. Exactly one of its properties is not
/// <see langword="null"/>.
/// </summary>
[JsonConverter(typeof(ScopeVariableJsonConverter))]
public record ScopeVariable
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ScopeVariable"/> class.
    /// </summary>
    internal ScopeVariable()
    {
    }

    /// <summary>
    /// Gets the value of the variable, or <see langword="null"/> if it is unavailable.
    /// </summary>
    public RemoteValue? Value { get; internal set; }

    /// <summary>
    /// Gets the reason that the value of the variable is unavailable, or <see langword="null"/> if it is available.
    /// </summary>
    public ScopeVariableUnavailableReason? UnavailableReason { get; internal set; }
}
