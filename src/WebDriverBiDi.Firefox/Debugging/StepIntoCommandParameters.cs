// <copyright file="StepIntoCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the moz:debugging.stepInto command.
/// </summary>
public class StepIntoCommandParameters : CommandParameters<StepIntoCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StepIntoCommandParameters"/> class.
    /// </summary>
    /// <param name="browsingContextId">The ID of the browsing context whose paused script to step.</param>
    public StepIntoCommandParameters(string browsingContextId)
    {
        this.BrowsingContextId = browsingContextId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "moz:debugging.stepInto";

    /// <summary>
    /// Gets or sets the ID of the browsing context whose paused script to step.
    /// </summary>
    [JsonPropertyName("context")]
    public string BrowsingContextId { get; set; }
}
