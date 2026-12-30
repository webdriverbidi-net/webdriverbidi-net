// <copyright file="BluetoothModuleSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/modules/bluetooth.md

namespace WebDriverBiDi.Docs.Code.Modules;

using System.Collections.Concurrent;
using System.Collections.Generic;
using WebDriverBiDi;
using WebDriverBiDi.Bluetooth;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;

/// <summary>
/// Snippets for Bluetooth module documentation. Compiled at build time to prevent API drift.
/// </summary>
public static class BluetoothModuleSamples
{
    /// <summary>
    /// Accessing the module.
    /// </summary>
    public static void AccessingModule(BiDiDriver driver)
    {
        #region AccessingModule
        BluetoothModule bluetooth = driver.Bluetooth;
        #endregion
    }

    /// <summary>
    /// Basic device simulation using preconnected peripheral.
    /// </summary>
    public static async Task BasicDeviceSimulation(BiDiDriver driver, string contextId)
    {
        #region BasicDeviceSimulation
        SimulatePreconnectedPeripheralCommandParameters parameters =
            new SimulatePreconnectedPeripheralCommandParameters(
                contextId,
                "00:00:00:00:00:00",
                "Test Device");
        parameters.ManufacturerData.Add(new BluetoothManufacturerData(
            0x004C,
            Convert.ToBase64String(new byte[] { 0x01, 0x02, 0x03 })));

        await driver.Bluetooth.SimulatePreconnectedPeripheralAsync(parameters);
        Console.WriteLine("Bluetooth device simulated");
        #endregion
    }

    /// <summary>
    /// Device with services.
    /// </summary>
    public static async Task DeviceWithServices(BiDiDriver driver, string contextId)
    {
        #region DevicewithServices
        SimulatePreconnectedPeripheralCommandParameters @params =
            new SimulatePreconnectedPeripheralCommandParameters(
                contextId,
                "AA:BB:CC:DD:EE:FF",
                "Heart Rate Monitor");
        // The Heart Rate service, 0x180D, as a full UUID
        @params.KnownServiceUUIDs.Add("0000180d-0000-1000-8000-00805f9b34fb");

        await driver.Bluetooth.SimulatePreconnectedPeripheralAsync(@params);
        Console.WriteLine("Bluetooth heart rate monitor simulated");
        #endregion
    }

    /// <summary>
    /// Basic advertisement.
    /// </summary>
    public static async Task BasicAdvertisement(BiDiDriver driver, string contextId)
    {
        #region BasicAdvertisement
        SimulateAdvertisementScanEntry scanEntry = new SimulateAdvertisementScanEntry(
            "00:00:00:00:00:00",
            -50);

        SimulateAdvertisementCommandParameters @params =
            new SimulateAdvertisementCommandParameters(contextId, scanEntry);

        await driver.Bluetooth.SimulateAdvertisementAsync(@params);
        Console.WriteLine("Bluetooth advertisement simulated");
        #endregion
    }

    /// <summary>
    /// Advertisement with signal strength (weak and strong).
    /// </summary>
    public static async Task AdvertisementWithSignalStrength(BiDiDriver driver, string contextId)
    {
        #region AdvertisementwithSignalStrength
        // Simulate weak signal
        SimulateAdvertisementScanEntry weakSignal = new SimulateAdvertisementScanEntry(
            "00:00:00:00:00:00",
            -80);
        await driver.Bluetooth.SimulateAdvertisementAsync(
            new SimulateAdvertisementCommandParameters(contextId, weakSignal));

        // Simulate strong signal
        SimulateAdvertisementScanEntry strongSignal = new SimulateAdvertisementScanEntry(
            "00:00:00:00:00:00",
            -30);
        await driver.Bluetooth.SimulateAdvertisementAsync(
            new SimulateAdvertisementCommandParameters(contextId, strongSignal));
        #endregion
    }

    /// <summary>
    /// Testing Bluetooth scanner.
    /// </summary>
    public static async Task TestingBluetoothScanner(BiDiDriver driver, string contextId)
    {
        #region TestingBluetoothScanner
        // A peripheral can be simulated only once the context has a simulated adapter
        await driver.Bluetooth.SimulateAdapterAsync(
            new SimulateAdapterCommandParameters(contextId, AdapterState.PoweredOn));

        SimulatePreconnectedPeripheralCommandParameters deviceParams =
            new SimulatePreconnectedPeripheralCommandParameters(
                contextId,
                "AA:BB:CC:DD:EE:FF",
                "Heart Rate Monitor");
        deviceParams.KnownServiceUUIDs.Add("0000180d-0000-1000-8000-00805f9b34fb");
        await driver.Bluetooth.SimulatePreconnectedPeripheralAsync(deviceParams);

        // requestDevice opens a device chooser; answer it by picking the first device offered. The event
        // repeats as the chooser finds devices, so answer each prompt only once.
        ConcurrentDictionary<string, bool> answeredPrompts = new ConcurrentDictionary<string, bool>();
        using EventObserver<RequestDevicePromptUpdatedEventArgs> promptObserver =
            driver.Bluetooth.OnRequestDevicePromptUpdated.AddObserver(async e =>
            {
                await Task.Yield();
                if (e.Devices.Count > 0 && answeredPrompts.TryAdd(e.PromptId, true))
                {
                    await driver.Bluetooth.HandleRequestDevicePromptAsync(
                        new HandleRequestDevicePromptAcceptCommandParameters(e.BrowsingContextId, e.PromptId, e.Devices[0].DeviceId));
                }
            }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
        await driver.Session.SubscribeAsync(
            new SubscribeCommandParameters(driver.Bluetooth.OnRequestDevicePromptUpdated.EventName));

        // Web Bluetooth exists only in a secure context, such as an https page
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com")
            { Wait = ReadinessState.Complete });

        // requestDevice needs a user gesture, which UserActivation supplies
        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                @"navigator.bluetooth.requestDevice({
                    filters: [{ services: ['heart_rate'] }]
                }).then(device => device.name)",
                new ContextTarget(contextId),
                true)
            {
                UserActivation = true,
            });

        if (result is EvaluateResultSuccess success &&
            success.Result is StringRemoteValue deviceNameValue)
        {
            string deviceName = deviceNameValue.Value;
            Console.WriteLine($"Found device: {deviceName}");
        }
        #endregion
    }

    /// <summary>
    /// Testing multiple devices.
    /// </summary>
    public static async Task TestingMultipleDevices(BiDiDriver driver, string contextId)
    {
        #region TestingMultipleDevices
        await driver.Bluetooth.SimulateAdapterAsync(
            new SimulateAdapterCommandParameters(contextId, AdapterState.PoweredOn));

        List<string> deviceAddresses = new List<string>
        {
            "AA:BB:CC:DD:EE:01",
            "AA:BB:CC:DD:EE:02",
            "AA:BB:CC:DD:EE:03"
        };

        foreach (string address in deviceAddresses)
        {
            SimulatePreconnectedPeripheralCommandParameters @params =
                new SimulatePreconnectedPeripheralCommandParameters(
                    contextId,
                    address,
                    $"Device {address[^2..]}");
            @params.KnownServiceUUIDs.Add("0000180f-0000-1000-8000-00805f9b34fb");

            await driver.Bluetooth.SimulatePreconnectedPeripheralAsync(@params);
        }

        // The chooser offers every matching device, and the event repeats as it finds them. Once all are
        // listed, report them and pick the last, answering each prompt only once.
        ConcurrentDictionary<string, bool> answeredPrompts = new ConcurrentDictionary<string, bool>();
        using EventObserver<RequestDevicePromptUpdatedEventArgs> promptObserver =
            driver.Bluetooth.OnRequestDevicePromptUpdated.AddObserver(async e =>
            {
                await Task.Yield();
                if (e.Devices.Count == deviceAddresses.Count && answeredPrompts.TryAdd(e.PromptId, true))
                {
                    Console.WriteLine($"Chooser offers {e.Devices.Count} device(s)");
                    await driver.Bluetooth.HandleRequestDevicePromptAsync(
                        new HandleRequestDevicePromptAcceptCommandParameters(e.BrowsingContextId, e.PromptId, e.Devices[^1].DeviceId));
                }
            }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
        await driver.Session.SubscribeAsync(
            new SubscribeCommandParameters(driver.Bluetooth.OnRequestDevicePromptUpdated.EventName));

        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com")
            { Wait = ReadinessState.Complete });

        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                @"navigator.bluetooth.requestDevice({
                    filters: [{ services: ['battery_service'] }],
                    acceptAllDevices: false
                }).then(device => device.id)",
                new ContextTarget(contextId),
                true)
            {
                UserActivation = true,
            });
        #endregion
    }

    /// <summary>
    /// Testing device connection.
    /// </summary>
    public static async Task TestingDeviceConnection(BiDiDriver driver, string contextId)
    {
        #region TestingDeviceConnection
        await driver.Bluetooth.SimulateAdapterAsync(
            new SimulateAdapterCommandParameters(contextId, AdapterState.PoweredOn));

        SimulatePreconnectedPeripheralCommandParameters deviceParams =
            new SimulatePreconnectedPeripheralCommandParameters(
                contextId,
                "11:22:33:44:55:66",
                "Temperature Sensor");
        deviceParams.KnownServiceUUIDs.Add("0000181a-0000-1000-8000-00805f9b34fb");
        await driver.Bluetooth.SimulatePreconnectedPeripheralAsync(deviceParams);

        // Answer the device chooser, once for each prompt, then the page's GATT connection attempt (0 is success)
        ConcurrentDictionary<string, bool> answeredPrompts = new ConcurrentDictionary<string, bool>();
        using EventObserver<RequestDevicePromptUpdatedEventArgs> promptObserver =
            driver.Bluetooth.OnRequestDevicePromptUpdated.AddObserver(async e =>
            {
                await Task.Yield();
                if (e.Devices.Count > 0 && answeredPrompts.TryAdd(e.PromptId, true))
                {
                    await driver.Bluetooth.HandleRequestDevicePromptAsync(
                        new HandleRequestDevicePromptAcceptCommandParameters(e.BrowsingContextId, e.PromptId, e.Devices[0].DeviceId));
                }
            }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
        using EventObserver<GattConnectionAttemptedEventArgs> connectionObserver =
            driver.Bluetooth.OnGattConnectionAttempted.AddObserver(async e =>
            {
                await Task.Yield();
                await driver.Bluetooth.SimulateGattConnectionResponseAsync(
                    new SimulateGattConnectionResponseCommandParameters(e.BrowsingContextId, e.Address, 0));
            }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
        await driver.Session.SubscribeAsync(
            new SubscribeCommandParameters(
                [
                    driver.Bluetooth.OnRequestDevicePromptUpdated.EventName,
                    driver.Bluetooth.OnGattConnectionAttempted.EventName,
                ]));

        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com")
            { Wait = ReadinessState.Complete });

        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                @"navigator.bluetooth.requestDevice({
                    filters: [{ services: ['environmental_sensing'] }]
                })
                .then(device => device.gatt.connect())
                .then(server => 'connected')
                .catch(err => `error: ${err.message}`)",
                new ContextTarget(contextId),
                true)
            {
                UserActivation = true,
            });

        if (result is EvaluateResultSuccess success &&
            success.Result is StringRemoteValue connectionValue)
        {
            string connectionStatus = connectionValue.Value;
            Console.WriteLine($"Connection status: {connectionStatus}");
        }
        #endregion
    }

    /// <summary>
    /// Simulate Bluetooth adapter state.
    /// </summary>
    public static async Task SimulateAdapter(BiDiDriver driver, string contextId)
    {
        #region SimulateAdapter
        // Simulate adapter powered on
        SimulateAdapterCommandParameters parameters =
            new SimulateAdapterCommandParameters(contextId, AdapterState.PoweredOn);
        await driver.Bluetooth.SimulateAdapterAsync(parameters);

        // Or simulate adapter absent or powered off
        await driver.Bluetooth.SimulateAdapterAsync(
            new SimulateAdapterCommandParameters(contextId, AdapterState.Absent));
        #endregion
    }

    /// <summary>
    /// Disable Bluetooth simulation.
    /// </summary>
    public static async Task DisableSimulation(BiDiDriver driver, string contextId)
    {
        #region DisableSimulation
        DisableSimulationCommandParameters parameters =
            new DisableSimulationCommandParameters(contextId);
        await driver.Bluetooth.DisableSimulationAsync(parameters);
        #endregion
    }

    /// <summary>
    /// Handle request device prompt - accept or cancel.
    /// </summary>
    public static async Task HandleRequestDevicePrompt(BiDiDriver driver)
    {
        #region HandleRequestDevicePrompt
        // Accept the prompt and select a device
        HandleRequestDevicePromptAcceptCommandParameters acceptParams =
            new HandleRequestDevicePromptAcceptCommandParameters(
                "contextId",
                "promptId",
                "deviceId");
        await driver.Bluetooth.HandleRequestDevicePromptAsync(acceptParams);

        // Or cancel the prompt
        HandleRequestDevicePromptCancelCommandParameters cancelParams =
            new HandleRequestDevicePromptCancelCommandParameters("contextId", "promptId");
        await driver.Bluetooth.HandleRequestDevicePromptAsync(cancelParams);
        #endregion
    }

    /// <summary>
    /// Simulate GATT service.
    /// </summary>
    public static async Task SimulateService(BiDiDriver driver, string contextId)
    {
        #region SimulateService
        SimulateServiceCommandParameters addParams =
            new SimulateServiceCommandParameters(
                contextId,
                "AA:BB:CC:DD:EE:FF",
                "0000180d-0000-1000-8000-00805f9b34fb",
                SimulateServiceType.Add);
        await driver.Bluetooth.SimulateServiceAsync(addParams);

        // Remove service
        SimulateServiceCommandParameters removeParams =
            new SimulateServiceCommandParameters(
                contextId,
                "AA:BB:CC:DD:EE:FF",
                "0000180d-0000-1000-8000-00805f9b34fb",
                SimulateServiceType.Remove);
        await driver.Bluetooth.SimulateServiceAsync(removeParams);
        #endregion
    }

    /// <summary>
    /// Simulate GATT characteristic.
    /// </summary>
    public static async Task SimulateCharacteristic(BiDiDriver driver, string contextId)
    {
        #region SimulateCharacteristic
        CharacteristicProperties properties = new CharacteristicProperties
        {
            IsRead = true,
            IsNotify = true,
        };

        SimulateCharacteristicCommandParameters parameters =
            new SimulateCharacteristicCommandParameters(
                contextId,
                "AA:BB:CC:DD:EE:FF",
                "0000180d-0000-1000-8000-00805f9b34fb",
                "00002a37-0000-1000-8000-00805f9b34fb",
                SimulateCharacteristicType.Add)
            {
                CharacteristicProperties = properties,
            };
        await driver.Bluetooth.SimulateCharacteristicAsync(parameters);
        #endregion
    }

    /// <summary>
    /// Simulate characteristic response.
    /// </summary>
    public static async Task SimulateCharacteristicResponse(BiDiDriver driver, string contextId)
    {
        #region SimulateCharacteristicResponse
        // Simulate successful read response (code 0 = success)
        SimulateCharacteristicResponseCommandParameters readParams =
            new SimulateCharacteristicResponseCommandParameters(
                contextId,
                "AA:BB:CC:DD:EE:FF",
                "0000180d-0000-1000-8000-00805f9b34fb",
                "00002a37-0000-1000-8000-00805f9b34fb",
                SimulateCharacteristicResponseType.Read,
                0)
            {
                Data = { 0x00, 0x64 },  // Flags (the rate is one byte), then a heart rate of 100
            };
        await driver.Bluetooth.SimulateCharacteristicResponseAsync(readParams);
        #endregion
    }

    /// <summary>
    /// Simulate GATT descriptor.
    /// </summary>
    public static async Task SimulateDescriptor(BiDiDriver driver, string contextId)
    {
        #region SimulateDescriptor
        SimulateDescriptorCommandParameters parameters =
            new SimulateDescriptorCommandParameters(
                contextId,
                "AA:BB:CC:DD:EE:FF",
                "0000180d-0000-1000-8000-00805f9b34fb",
                "00002a37-0000-1000-8000-00805f9b34fb",
                "00002901-0000-1000-8000-00805f9b34fb",
                SimulateDescriptorType.Add);
        await driver.Bluetooth.SimulateDescriptorAsync(parameters);
        #endregion
    }

    /// <summary>
    /// Simulate descriptor response.
    /// </summary>
    public static async Task SimulateDescriptorResponse(BiDiDriver driver, string contextId)
    {
        #region SimulateDescriptorResponse
        SimulateDescriptorResponseCommandParameters parameters =
            new SimulateDescriptorResponseCommandParameters(
                contextId,
                "AA:BB:CC:DD:EE:FF",
                "0000180d-0000-1000-8000-00805f9b34fb",
                "00002a37-0000-1000-8000-00805f9b34fb",
                "00002901-0000-1000-8000-00805f9b34fb",
                SimulateDescriptorResponseType.Read,
                0)
            {
                Data = { 0x48, 0x65, 0x61, 0x72, 0x74, 0x20, 0x52, 0x61, 0x74, 0x65 },
            };
        await driver.Bluetooth.SimulateDescriptorResponseAsync(parameters);
        #endregion
    }

    /// <summary>
    /// Simulate GATT connection response.
    /// </summary>
    public static async Task SimulateGattConnectionResponse(BiDiDriver driver, string contextId)
    {
        #region SimulateGattConnectionResponse
        // Code 0 = success
        SimulateGattConnectionResponseCommandParameters successParams =
            new SimulateGattConnectionResponseCommandParameters(
                contextId,
                "AA:BB:CC:DD:EE:FF",
                0);
        await driver.Bluetooth.SimulateGattConnectionResponseAsync(successParams);
        #endregion
    }

    /// <summary>
    /// Simulate GATT disconnection.
    /// </summary>
    public static async Task SimulateGattDisconnection(BiDiDriver driver, string contextId)
    {
        #region SimulateGattDisconnection
        SimulateGattDisconnectionCommandParameters parameters =
            new SimulateGattDisconnectionCommandParameters(contextId, "AA:BB:CC:DD:EE:FF");
        await driver.Bluetooth.SimulateGattDisconnectionAsync(parameters);
        #endregion
    }

    /// <summary>
    /// Request device prompt updated event.
    /// </summary>
    public static async Task RequestDevicePromptUpdated(BiDiDriver driver)
    {
        #region RequestDevicePromptUpdated
        driver.Bluetooth.OnRequestDevicePromptUpdated.AddObserver((RequestDevicePromptUpdatedEventArgs e) =>
        {
            Console.WriteLine($"Prompt {e.PromptId} in context {e.BrowsingContextId}");
            foreach (RequestDeviceInfo device in e.Devices)
            {
                Console.WriteLine($"  Device: {device.DeviceName} ({device.DeviceId})");
            }
        });

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Bluetooth.OnRequestDevicePromptUpdated.EventName);
        await driver.Session.SubscribeAsync(subscribe);
        #endregion
    }

    /// <summary>
    /// GATT connection attempted event.
    /// </summary>
    public static async Task GattConnectionAttempted(BiDiDriver driver)
    {
        #region GattConnectionAttempted
        driver.Bluetooth.OnGattConnectionAttempted.AddObserver((GattConnectionAttemptedEventArgs e) =>
        {
            Console.WriteLine($"GATT connection attempted: {e.Address} in context {e.BrowsingContextId}");
        });

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Bluetooth.OnGattConnectionAttempted.EventName);
        await driver.Session.SubscribeAsync(subscribe);
        #endregion
    }

    /// <summary>
    /// Characteristic event generated.
    /// </summary>
    public static async Task CharacteristicEventGenerated(BiDiDriver driver)
    {
        #region CharacteristicEventGenerated
        driver.Bluetooth.OnCharacteristicEventGenerated.AddObserver((CharacteristicEventGeneratedEventArgs e) =>
        {
            Console.WriteLine($"Characteristic {e.CharacteristicUuid} event: {e.Type}");
        });

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Bluetooth.OnCharacteristicEventGenerated.EventName);
        await driver.Session.SubscribeAsync(subscribe);
        #endregion
    }

    /// <summary>
    /// Descriptor event generated.
    /// </summary>
    public static async Task DescriptorEventGenerated(BiDiDriver driver)
    {
        #region DescriptorEventGenerated
        driver.Bluetooth.OnDescriptorEventGenerated.AddObserver((DescriptorEventGeneratedEventArgs e) =>
        {
            Console.WriteLine($"Descriptor {e.DescriptorUuid} event: {e.Type}");
        });

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Bluetooth.OnDescriptorEventGenerated.EventName);
        await driver.Session.SubscribeAsync(subscribe);
        #endregion
    }
}
