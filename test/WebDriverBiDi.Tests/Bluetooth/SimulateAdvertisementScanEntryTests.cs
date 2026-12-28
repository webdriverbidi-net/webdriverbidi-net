namespace WebDriverBiDi.Bluetooth;

using System.Text.Json;
using Newtonsoft.Json.Linq;

public class SimulateAdvertisementScanEntryTests
{
    [Fact]
    public void TestCanSerialize()
    {
        SimulateAdvertisementScanEntry properties = new("08:08:08:08:08", -10.1);
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        // ScanRecord serialization is tested in its own set of tests,
        // so its serialized structure need not be fully verified here.
        Assert.True(serialized.ContainsKey("deviceAddress"));
        JToken? address = serialized["deviceAddress"];
        Assert.NotNull(address);
        Assert.Equal(JTokenType.String, address.Type);
        Assert.Equal("08:08:08:08:08", address.Value<string>());

        Assert.True(serialized.ContainsKey("rssi"));
        JToken? rssi = serialized["rssi"];
        Assert.NotNull(rssi);
        Assert.Equal(JTokenType.Float, rssi.Type);
        Assert.Equal(-10.1, rssi.Value<double>());

        Assert.True(serialized.ContainsKey("scanRecord"));
        JToken? scanRecord = serialized["scanRecord"];
        Assert.NotNull(scanRecord);
        Assert.Equal(JTokenType.Object, scanRecord.Type);
    }

    [Fact]
    public void TestCanSerializeIntegerValuedRssi()
    {
        // An integer-valued signal strength is still written with a decimal point, as every double the
        // library sends is.
        SimulateAdvertisementScanEntry properties = new("08:08:08:08:08", -50);
        string json = JsonSerializer.Serialize(properties);
        Assert.Contains("\"rssi\":-50.0", json);
        JObject serialized = JObject.Parse(json);
        JToken? rssi = serialized["rssi"];
        Assert.NotNull(rssi);
        Assert.Equal(JTokenType.Float, rssi.Type);
        Assert.Equal(-50.0, rssi.Value<double>());
    }

    [Fact]
    public void TestCanSetScanRecord()
    {
        ScanRecord scanRecord = new() { Name = "myDevice" };
        SimulateAdvertisementScanEntry properties = new("08:08:08:08:08", -50) { ScanRecord = scanRecord };
        Assert.Same(scanRecord, properties.ScanRecord);
    }
}
