// <copyright file="SimulateAdapterCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Bluetooth;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the bluetooth.simulateAdapter command.
/// </summary>
public class SimulateAdapterCommandParameters : CommandParameters<SimulateAdapterCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SimulateAdapterCommandParameters"/> class.
    /// </summary>
    /// <param name="browsingContextId">The ID of the browsing context for which to simulate the Bluetooth adapter.</param>
    /// <param name="state">The simulated state of the Bluetooth adapter.</param>
    public SimulateAdapterCommandParameters(string browsingContextId, AdapterState state)
    {
        this.BrowsingContextId = browsingContextId;
        this.State = state;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "bluetooth.simulateAdapter";

    /// <summary>
    /// Gets or sets the ID of the browsing context for which to simulate the Bluetooth adapter.
    /// </summary>
    /// <remarks>
    /// The ID must be that of a top-level browsing context. The remote end rejects any other with an
    /// <c>invalid argument</c> error.
    /// </remarks>
    [JsonPropertyName("context")]
    public string BrowsingContextId { get; set; }

    /// <summary>
    /// Gets or sets the simulated state of the Bluetooth adapter.
    /// </summary>
    [JsonPropertyName("state")]
    public AdapterState State { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the simulated Bluetooth adapter supports Low Energy.
    /// When <see langword="null"/>, the property is omitted and the remote end applies its default.
    /// </summary>
    /// <remarks>
    /// The value describes an adapter as it is created. When the browsing context already has a simulated
    /// adapter, a command that carries a non-null value is rejected by the remote end with an
    /// <c>invalid argument</c> error; send it as <see langword="null"/> to update such an adapter.
    /// </remarks>
    [JsonPropertyName("leSupported")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsLowEnergySupported { get; set; }
}
