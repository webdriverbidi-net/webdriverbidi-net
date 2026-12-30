// <copyright file="SimulateCharacteristicResponseCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Bluetooth;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the bluetooth.simulateCharacteristicResponse command.
/// </summary>
public class SimulateCharacteristicResponseCommandParameters : CommandParameters<SimulateCharacteristicResponseCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SimulateCharacteristicResponseCommandParameters"/> class.
    /// </summary>
    /// <param name="browsingContextId">The ID of the browsing context for which to simulate the characteristic response on the Bluetooth adapter.</param>
    /// <param name="address">The address of the simulated device.</param>
    /// <param name="serviceUuid">The UUID of the service that contains the characteristic.</param>
    /// <param name="characteristicUuid">The UUID of the characteristic to simulate.</param>
    /// <param name="type">The <see cref="SimulateCharacteristicResponseType"/> value for the type of simulation for the characteristic response.</param>
    /// <param name="code">The code of the simulated characteristic response.</param>
    public SimulateCharacteristicResponseCommandParameters(string browsingContextId, string address, string serviceUuid, string characteristicUuid, SimulateCharacteristicResponseType type, uint code)
    {
        this.BrowsingContextId = browsingContextId;
        this.Address = address;
        this.ServiceUuid = serviceUuid;
        this.CharacteristicUuid = characteristicUuid;
        this.Type = type;
        this.Code = code;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "bluetooth.simulateCharacteristicResponse";

    /// <summary>
    /// Gets or sets the ID of the browsing context for which to simulate a characteristic response on the Bluetooth adapter.
    /// </summary>
    [JsonPropertyName("context")]
    public string BrowsingContextId { get; set; }

    /// <summary>
    /// Gets or sets the address of the device for which to simulate the characteristic response.
    /// </summary>
    [JsonPropertyName("address")]
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets the UUID of the service that contains the characteristic.
    /// </summary>
    [JsonPropertyName("serviceUuid")]
    public string ServiceUuid { get; set; }

    /// <summary>
    /// Gets or sets the UUID of the characteristic to simulate.
    /// </summary>
    [JsonPropertyName("characteristicUuid")]
    public string CharacteristicUuid { get; set; }

    /// <summary>
    /// Gets or sets the type of simulation of the characteristic response.
    /// </summary>
    [JsonPropertyName("type")]
    public SimulateCharacteristicResponseType Type { get; set; }

    /// <summary>
    /// Gets or sets the code of the simulated characteristic response.
    /// </summary>
    [JsonPropertyName("code")]
    public uint Code { get; set; }

    /// <summary>
    /// Gets the data for the simulated characteristic response.
    /// </summary>
    /// <remarks>
    /// This property is optional in the protocol. An empty list means "not specified": the
    /// property is omitted from the JSON payload entirely; an empty array is never sent. Add
    /// entries to the list to populate it. A successful response to a read needs data: the
    /// specification reads this value without saying what happens when it is missing, and
    /// Chromium rejects a successful read without data, and a failed read with data. A
    /// successful read of a zero-length value therefore cannot be sent with this property.
    /// </remarks>
    [JsonIgnore]
    public List<uint> Data { get; } = [];

    /// <summary>
    /// Gets the data for the simulated characteristic response, for serialization purposes.
    /// </summary>
    [JsonPropertyName("data")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal List<uint>? SerializableData
    {
        get
        {
            if (this.Data.Count == 0)
            {
                return null;
            }

            return this.Data;
        }
    }
}
