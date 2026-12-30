namespace WebDriverBiDi.Bluetooth;

using TestUtilities;

public class BluetoothModuleTests
{
    [Fact]
    public async Task TestDisableSimulation()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        Task<DisableSimulationCommandResult> task = module.DisableSimulationAsync(new DisableSimulationCommandParameters("myContextId"), cancellationToken: TestContext.Current.CancellationToken);
        DisableSimulationCommandResult result = await task;

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestHandleRequestDevicePromptCommandAcceptingPrompt()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        HandleRequestDevicePromptCommandResult result = await module.HandleRequestDevicePromptAsync(new HandleRequestDevicePromptAcceptCommandParameters("myContextId", "myPromptId", "myDeviceId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestHandleRequestDevicePromptCommandCancelingPrompt()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        HandleRequestDevicePromptCommandResult result = await module.HandleRequestDevicePromptAsync(new HandleRequestDevicePromptCancelCommandParameters("myContextId", "myPromptId"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestSimulateAdapterCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        SimulateAdapterCommandResult result = await module.SimulateAdapterAsync(new SimulateAdapterCommandParameters("myContextId", AdapterState.PoweredOn), cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestSimulateAdvertisementCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        SimulateAdvertisementCommandResult result = await module.SimulateAdvertisementAsync(new SimulateAdvertisementCommandParameters("myContextId", new SimulateAdvertisementScanEntry("08:08:08:08:08", -10)), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestSimulateCharacteristic()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        SimulateCharacteristicCommandResult result = await module.SimulateCharacteristicAsync(new SimulateCharacteristicCommandParameters("myContextId", "myAddress", "my-service-uuid", "my-characteristic-uuid", SimulateCharacteristicType.Add), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestSimulateCharacteristicResponse()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        SimulateCharacteristicResponseCommandResult result = await module.SimulateCharacteristicResponseAsync(new SimulateCharacteristicResponseCommandParameters("myContextId", "myAddress", "my-service-uuid", "my-characteristic-uuid", SimulateCharacteristicResponseType.Read, 0), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestSimulateDescriptor()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        SimulateDescriptorCommandResult result = await module.SimulateDescriptorAsync(new SimulateDescriptorCommandParameters("myContextId", "myAddress", "my-service-uuid", "my-characteristic-uuid", "my-descriptor-uuid", SimulateDescriptorType.Add), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestSimulateDescriptorResponse()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        SimulateDescriptorResponseCommandResult result = await module.SimulateDescriptorResponseAsync(new SimulateDescriptorResponseCommandParameters("myContextId", "myAddress", "my-service-uuid", "my-characteristic-uuid", "my-descriptor-uuid", SimulateDescriptorResponseType.Read, 0), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestSimulateGattConnectionResponse()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        SimulateGattConnectionResponseCommandResult result = await module.SimulateGattConnectionResponseAsync(new SimulateGattConnectionResponseCommandParameters("myContextId", "myAddress", 0), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestSimulateGattDisconnection()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        SimulateGattDisconnectionCommandResult result = await module.SimulateGattDisconnectionAsync(new SimulateGattDisconnectionCommandParameters("myContextId", "myAddress"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestSimulatePreconnectedPeripheralCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        SimulatePreconnectedPeripheralCommandResult result = await module.SimulatePreconnectedPeripheralAsync(new SimulatePreconnectedPeripheralCommandParameters("myContextId", "08:08:08:08:08", "myDeviceName"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestSimulateService()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            string responseJson = $$"""
                                  {
                                    "type": "success",
                                    "id": {{e.SentCommandId}},
                                    "result": {}
                                  }
                                  """;
            await connection.RaiseDataReceivedEventAsync(responseJson);
        });

        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        SimulateServiceCommandResult result = await module.SimulateServiceAsync(new SimulateServiceCommandParameters("myContextId", "myAddress", "my-service-uuid", SimulateServiceType.Add), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task TestCanReceiveCharacteristicEventGeneratedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "bluetooth.characteristicEventGenerated",
                             "params": {
                               "context": "myContext",
                               "address": "myAddress",
                               "serviceUuid": "my-service-uuid",
                               "characteristicUuid": "my-characteristic-uuid",
                               "type": "read"
                             }
                           }
                           """;
        CharacteristicEventGeneratedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnCharacteristicEventGenerated, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("myAddress", eventArgs.Address);
        Assert.Equal("my-service-uuid", eventArgs.ServiceUuid);
        Assert.Equal("my-characteristic-uuid", eventArgs.CharacteristicUuid);
        Assert.Equal(CharacteristicEventGeneratedType.Read, eventArgs.Type);
        Assert.Null(eventArgs.Data);
    }

    [Fact]
    public async Task TestCanReceiveDescriptorEventGeneratedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "bluetooth.descriptorEventGenerated",
                             "params": {
                               "context": "myContext",
                               "address": "myAddress",
                               "serviceUuid": "my-service-uuid",
                               "characteristicUuid": "my-characteristic-uuid",
                               "descriptorUuid": "my-descriptor-uuid",
                               "type": "read"
                             }
                           }
                           """;
        DescriptorEventGeneratedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnDescriptorEventGenerated, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("myAddress", eventArgs.Address);
        Assert.Equal("my-service-uuid", eventArgs.ServiceUuid);
        Assert.Equal("my-characteristic-uuid", eventArgs.CharacteristicUuid);
        Assert.Equal("my-descriptor-uuid", eventArgs.DescriptorUuid);
        Assert.Equal(DescriptorEventGeneratedType.Read, eventArgs.Type);
        Assert.Null(eventArgs.Data);
    }

    [Fact]
    public async Task TestGattConnectionAttemptedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "bluetooth.gattConnectionAttempted",
                             "params": {
                               "context": "myContext",
                               "address": "myAddress"
                             }
                           }
                           """;
        GattConnectionAttemptedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnGattConnectionAttempted, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("myAddress", eventArgs.Address);
    }

    [Fact]
    public async Task TestCanReceiveRequestDevicePromptUpdatedEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        BluetoothModule module = driver.Bluetooth;

        string eventJson = """
                           {
                             "type": "event",
                             "method": "bluetooth.requestDevicePromptUpdated",
                             "params": {
                               "context": "myContext",
                               "prompt": "myPrompt",
                               "devices": [
                                 {
                                   "id": "myDeviceId",
                                   "name": "myDeviceName"
                                 }
                               ]
                             }
                           }
                           """;
        RequestDevicePromptUpdatedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, module.OnRequestDevicePromptUpdated, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal("myContext", eventArgs.BrowsingContextId);
        Assert.Equal("myPrompt", eventArgs.PromptId);
        Assert.Single(eventArgs.Devices);
        Assert.Equal("myDeviceId", eventArgs.Devices[0].DeviceId);
        Assert.Equal("myDeviceName", eventArgs.Devices[0].DeviceName);
    }
}
