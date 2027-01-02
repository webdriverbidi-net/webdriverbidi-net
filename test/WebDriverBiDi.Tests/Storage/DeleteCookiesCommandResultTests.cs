namespace WebDriverBiDi.Storage;

using System.Text.Json;

public class DeleteCookiesCommandResultTests
{
    [Fact]
    public void TestCanDeserialize()
    {
        string json = """
                      {
                        "partitionKey": {
                          "userContext": "myUserContext",
                          "sourceOrigin": "mySourceOrigin",
                          "extraPropertyName": "extraPropertyValue"
                        }
                      }
                      """;
        DeleteCookiesCommandResult? result = JsonSerializer.Deserialize<DeleteCookiesCommandResult>(json);
        Assert.NotNull(result);

        Assert.NotNull(result.PartitionKey);
        Assert.Equal("myUserContext", result.PartitionKey.UserContextId);
        Assert.Equal("mySourceOrigin", result.PartitionKey.SourceOrigin);
        Assert.Single(result.PartitionKey.AdditionalData);
        Assert.True(result.PartitionKey.AdditionalData.ContainsKey("extraPropertyName"));
        Assert.Equal("extraPropertyValue", result.PartitionKey.AdditionalData["extraPropertyName"]);
    }

    [Fact]
    public void TestCanDeserializeWithMissingData()
    {
        string json = """
                      {
                        "partitionKey": {}
                      }
                      """;
        DeleteCookiesCommandResult? result = JsonSerializer.Deserialize<DeleteCookiesCommandResult>(json);
        Assert.NotNull(result);

        Assert.NotNull(result.PartitionKey);
        Assert.Null(result.PartitionKey.UserContextId);
        Assert.Null(result.PartitionKey.SourceOrigin);
        Assert.Empty(result.PartitionKey.AdditionalData);
    }

    [Fact]
    public void TestDeserializingWithMissingPartitionThrows()
    {
        string json = "{}";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<DeleteCookiesCommandResult>(json));
    }

    [Fact]
    public void TestDeserializingWithInvalidPartitionDataTypeThrows()
    {
        string json = """
                      {
                        "partitionKey": "invalidPartitionType"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<DeleteCookiesCommandResult>(json));
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "partitionKey": {
                          "userContext": "myUserContext",
                          "sourceOrigin": "mySourceOrigin",
                          "extraPropertyName": "extraPropertyValue"
                        }
                      }
                      """;
        DeleteCookiesCommandResult? result = JsonSerializer.Deserialize<DeleteCookiesCommandResult>(json);
        Assert.NotNull(result);
        DeleteCookiesCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
