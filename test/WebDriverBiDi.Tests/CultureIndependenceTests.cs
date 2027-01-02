namespace WebDriverBiDi;

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Newtonsoft.Json.Linq;
using WebDriverBiDi.JsonConverters;
using WebDriverBiDi.Network;
using WebDriverBiDi.Script;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Verifies that what is exchanged with the remote end does not depend on the current culture.
/// </summary>
public sealed class CultureIndependenceTests : IDisposable
{
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;

    public CultureIndependenceTests()
    {
        // The Thai calendar counts years from 543 BC. The number symbols are set here, so that they do not
        // depend on the culture data of the machine.
        CultureInfo culture = (CultureInfo)new CultureInfo("th-TH").Clone();
        Assert.IsType<ThaiBuddhistCalendar>(culture.DateTimeFormat.Calendar);
        culture.NumberFormat.NegativeSign = "~";
        culture.NumberFormat.NumberDecimalSeparator = ",";
        CultureInfo.CurrentCulture = culture;
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = this.originalCulture;
    }

    [Fact]
    public void TestDoubleIsWrittenWithInvariantSymbols()
    {
        string json = JsonSerializer.Serialize(new DoubleWrapper { Value = -1.5 });
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("Value"));
        JToken? value = serialized["Value"];
        Assert.NotNull(value);
        Assert.Equal(JTokenType.Float, value.Type);
        Assert.Equal(-1.5, value.Value<double>());
    }

    [Fact]
    public void TestBigIntegerIsWrittenAndReadWithInvariantSymbols()
    {
        string json = JsonSerializer.Serialize(LocalValue.BigInt(new BigInteger(-5)));
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("bigint", type.Value<string>());

        Assert.True(serialized.ContainsKey("value"));
        JToken? value = serialized["value"];
        Assert.NotNull(value);
        Assert.Equal(JTokenType.String, value.Type);
        Assert.Equal("-5", value.Value<string>());

        Assert.Equal(new BigInteger(-5), JsonSerializer.Deserialize<BigIntegerRemoteValue>("""{"type":"bigint","value":"-5"}""")!.Value);
    }

    [Fact]
    public void TestDateIsWrittenInTheGregorianCalendar()
    {
        DateTime value = new(2026, 8, 30, 12, 0, 0, DateTimeKind.Utc);

        string json = JsonSerializer.Serialize(LocalValue.Date(value));
        JObject serialized = JsonExtensions.ParseKeepingDateText(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("date", type.Value<string>());

        Assert.True(serialized.ContainsKey("value"));
        JToken? date = serialized["value"];
        Assert.NotNull(date);
        Assert.Equal(JTokenType.String, date.Type);
        Assert.Equal("2026-08-30T12:00:00.000Z", date.Value<string>());

        string headerJson = JsonSerializer.Serialize(new SetCookieHeader("name", "value") { Expires = value });
        JObject serializedHeader = JObject.Parse(headerJson);

        Assert.True(serializedHeader.ContainsKey("expiry"));
        JToken? expiry = serializedHeader["expiry"];
        Assert.NotNull(expiry);
        Assert.Equal(JTokenType.String, expiry.Type);
        Assert.Equal("Sun, 30 Aug 2026 12:00:00 GMT", expiry.Value<string>());
    }

    [Theory]
    [InlineData("+002020-07-19T23:47:19.856Z", "2020-07-19T23:47:19.8560000Z")]
    [InlineData("+010000-01-01T00:00:00.000Z", "9999-12-31T23:59:59.9999999Z")]
    [InlineData("-000001-01-01T00:00:00.000Z", "0001-01-01T00:00:00.0000000Z")]
    [InlineData("0000-02-29T00:00:00.000Z", "0001-01-01T00:00:00.0000000Z")]
    public void TestDateWithUnusualYearIsReadInTheGregorianCalendar(string received, string expected)
    {
        DateRemoteValue? value = JsonSerializer.Deserialize<DateRemoteValue>($$"""{"type":"date","value":"{{received}}"}""");

        Assert.Equal(expected, value!.Value.ToString("O", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void TestEnumMemberNameIsLoweredWithInvariantCasing()
    {
        // Turkish lowers I to a dotless i.
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
        Assert.NotEqual("i", "I".ToLower(CultureInfo.CurrentCulture));

        StringEnumValueConverter<CapitalizedEnum> converter = new();

        Assert.Equal("initial", converter.GetString(CapitalizedEnum.Initial));
    }

    private enum CapitalizedEnum
    {
        Initial,
    }

    private sealed class DoubleWrapper
    {
        [JsonConverter(typeof(FixedDoubleJsonConverter))]
        public double Value { get; set; }
    }
}
