namespace WebDriverBiDi.Network;

using System.Text.Json;

public class ReadOnlyHeaderTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
    };

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "request": "myRequestId",
                        "url": "requestUrl",
                        "method": "get",
                        "headers": [
                          {
                            "name": "headerName",
                            "value": {
                              "type": "string",
                              "value": "headerValue"
                            }
                          }
                        ],
                        "cookies": [],
                        "destination": "document",
                        "initiatorType": "other",
                        "headersSize": 0,
                        "bodySize": 0,
                        "timings": {
                          "timeOrigin": 1,
                          "requestTime": 2,
                          "redirectStart": 3,
                          "redirectEnd": 4,
                          "fetchStart": 5,
                          "dnsStart": 6,
                          "dnsEnd": 7,
                          "connectStart": 8,
                          "connectEnd": 9,
                          "tlsStart": 10,
                          "requestStart": 11,
                          "responseStart": 12,
                          "responseEnd": 13
                        }
                      }
                      """;
        RequestData? request = JsonSerializer.Deserialize<RequestData>(json);
        Assert.NotNull(request);
        ReadOnlyHeader header = request.Headers[0];
        ReadOnlyHeader copy = header with { };
        Assert.Equal(header, copy);
    }

    [Fact]
    public void TestCanDeserializeHeader()
    {
        string json = """
                      {
                        "name": "headerName",
                        "value": {
                          "type": "string",
                          "value": "headerValue"
                        }
                      }
                      """;
        ReadOnlyHeader? header = JsonSerializer.Deserialize<ReadOnlyHeader>(json, this.options);
        Assert.NotNull(header);

        Assert.Equal("headerName", header.Name);
        Assert.Equal(BytesValueType.String, header.Value.Type);
        Assert.Equal("headerValue", header.Value.Value);
    }

    [Fact]
    public void TestCanDeserializeHeaderWithBinaryValue()
    {
        byte[] byteArray = new byte[] { 0x41, 0x42, 0x43 };
        string base64Value = Convert.ToBase64String(byteArray);
        string json = $$"""
                      {
                        "name": "headerName",
                        "value": {
                          "type": "base64",
                          "value": "{{base64Value}}"
                        }
                      }
                      """;
        ReadOnlyHeader? header = JsonSerializer.Deserialize<ReadOnlyHeader>(json, this.options);
        Assert.NotNull(header);

        Assert.Equal("headerName", header.Name);
        Assert.Equal(BytesValueType.Base64, header.Value.Type);
        Assert.Equal(base64Value, header.Value.Value);
    }

    [Fact]
    public void TestDeserializingWithMissingNameThrows()
    {
        string json = """
                      {
                        "value": {
                          "type": "string",
                          "value": "headerValue"
                        }
                      }
                      """;
        Assert.Contains("missing required properties including: 'name", Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyHeader>(json, this.options)).Message);
    }

    [Fact]
    public void TestDeserializingWithInvalidNameTypeThrows()
    {
        string json = """
                      {
                        "name": {},
                        "value": {
                          "type": "string",
                          "value": "headerValue"
                        }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyHeader>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullNameThrows()
    {
        string json = """
                      {
                        "name": null,
                        "value": {
                          "type": "string",
                          "value": "headerValue"
                        }
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyHeader>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingValueThrows()
    {
        string json = """
                      {
                        "name": "headerName"
                      }
                      """;
        Assert.Contains("missing required properties including: 'value", Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyHeader>(json, this.options)).Message);
    }

    [Fact]
    public void TestDeserializingWithInvalidValueTypeThrows()
    {
        string json = """
                      {
                        "name": "headerName",
                        "value": "headerValue"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyHeader>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullValueThrows()
    {
        string json = """
                      {
                        "name": "headerName",
                        "value": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyHeader>(json, this.options));
    }
}
