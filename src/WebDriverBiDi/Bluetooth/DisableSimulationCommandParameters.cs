// <copyright file="DisableSimulationCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Bluetooth;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the bluetooth.disableSimulation command.
/// </summary>
public class DisableSimulationCommandParameters : CommandParameters<DisableSimulationCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DisableSimulationCommandParameters"/> class.
    /// </summary>
    /// <param name="browsingContextId">The ID of the browsing context for which to disable simulation of the Bluetooth adapter.</param>
    public DisableSimulationCommandParameters(string browsingContextId)
    {
        this.BrowsingContextId = browsingContextId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "bluetooth.disableSimulation";

    /// <summary>
    /// Gets or sets the ID of the browsing context for which to disable simulation of the Bluetooth adapter.
    /// </summary>
    /// <remarks>
    /// The ID must be that of a top-level browsing context. The remote end rejects any other with an
    /// <c>invalid argument</c> error.
    /// </remarks>
    [JsonPropertyName("context")]
    public string BrowsingContextId { get; set; }
}
