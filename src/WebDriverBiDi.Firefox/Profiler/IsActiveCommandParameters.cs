// <copyright file="IsActiveCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the moz:profiler.isActive command.
/// </summary>
public class IsActiveCommandParameters : CommandParameters<IsActiveCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IsActiveCommandParameters"/> class.
    /// </summary>
    public IsActiveCommandParameters()
    {
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "moz:profiler.isActive";
}
