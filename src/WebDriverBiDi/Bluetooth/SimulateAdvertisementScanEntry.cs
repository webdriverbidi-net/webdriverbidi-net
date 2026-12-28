// <copyright file="SimulateAdvertisementScanEntry.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Bluetooth;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Provides the data for a single simulated Bluetooth advertisement: the peripheral that sent it, the
/// strength at which it was received, and the scan record it advertised.
/// </summary>
public class SimulateAdvertisementScanEntry
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SimulateAdvertisementScanEntry"/> class.
    /// </summary>
    /// <param name="deviceAddress">The physical address of the simulated Bluetooth peripheral.</param>
    /// <param name="rssi">The simulated strength of signal, as expressed in dBm.</param>
    public SimulateAdvertisementScanEntry(string deviceAddress, double rssi)
    {
        this.DeviceAddress = deviceAddress;
        this.Rssi = rssi;
    }

    /// <summary>
    /// Gets or sets the physical address of the simulated Bluetooth peripheral that sent this
    /// advertisement.
    /// </summary>
    /// <remarks>
    /// The address identifies the peripheral exactly, rather than by prefix: the remote end looks it up
    /// among the adapter's simulated devices, and creates a device for the address if none exists yet.
    /// </remarks>
    [JsonPropertyName("deviceAddress")]
    public string DeviceAddress { get; set; }

    /// <summary>
    /// Gets or sets the received signal strength indicator (RSSI) of the simulated Bluetooth device, in dBm.
    /// </summary>
    [JsonPropertyName("rssi")]
    [JsonConverter(typeof(FixedDoubleJsonConverter))]
    public double Rssi { get; set; }

    /// <summary>
    /// Gets or sets the scan record data for this advertisement scan entry.
    /// </summary>
    [JsonPropertyName("scanRecord")]
    public ScanRecord ScanRecord { get; set; } = new();
}
