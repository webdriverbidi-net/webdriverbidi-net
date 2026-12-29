namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Script;

public partial class ScopeVariableTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCanDeserializeWithValue()
    {
        string json = """
                      {
                        "type": "string",
                        "value": "myValue"
                      }
                      """;
        ScopeVariable? variable = JsonSerializer.Deserialize<ScopeVariable>(json, this.options);
        Assert.NotNull(variable);
        Assert.Equal("myValue", Assert.IsType<StringRemoteValue>(variable.Value).Value);
        Assert.Null(variable.UnavailableReason);
    }

    [Fact]
    public void TestCanDeserializeWhenTypeIsNotFirstProperty()
    {
        string json = """
                      {
                        "value": [{ "type": "uninitialized" }],
                        "type": "array"
                      }
                      """;
        // The type of a nested value is not the type of the variable, so this reads as a remote value.
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ScopeVariable>(json, this.options));

        json = """
               {
                 "value": 21,
                 "type": "number"
               }
               """;
        ScopeVariable? variable = JsonSerializer.Deserialize<ScopeVariable>(json, this.options);
        Assert.NotNull(variable);
        Assert.Equal(21, Assert.IsType<NumberRemoteValue>(variable.Value).Value);
    }

    [Theory]
    [InlineData("missingArguments", ScopeVariableUnavailableReason.MissingArguments)]
    [InlineData("optimizedOut", ScopeVariableUnavailableReason.OptimizedOut)]
    [InlineData("uninitialized", ScopeVariableUnavailableReason.Uninitialized)]
    public void TestCanDeserializeWithUnavailableReason(string type, ScopeVariableUnavailableReason expectedReason)
    {
        string json = $$"""
                      {
                        "type": "{{type}}"
                      }
                      """;
        ScopeVariable? variable = JsonSerializer.Deserialize<ScopeVariable>(json, this.options);
        Assert.NotNull(variable);
        Assert.Equal(expectedReason, variable.UnavailableReason);
        Assert.Null(variable.Value);
    }

    [Fact]
    public void TestCopySemantics()
    {
        ScopeVariable? variable = JsonSerializer.Deserialize<ScopeVariable>("""{ "type": "optimizedOut" }""", this.options);
        Assert.NotNull(variable);
        ScopeVariable copy = variable with { };
        Assert.Equal(variable, copy);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "type": 1 }""")]
    [InlineData("""{ "type": "invalid" }""")]
    [InlineData("\"optimizedOut\"")]
    public void TestDeserializingInvalidVariableThrows(string json)
    {
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ScopeVariable>(json, this.options));
    }

    [Fact]
    public void TestCannotSerialize()
    {
        ScopeVariable? variable = JsonSerializer.Deserialize<ScopeVariable>("""{ "type": "optimizedOut" }""", this.options);
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(variable, this.options));
    }

    [Fact]
    public void TestCanDeserializeWithConsumerSourceGeneratedContext()
    {
        // The generator runs in this assembly, which sees only the library's public API, as a consumer's does.
        object? variable = JsonSerializer.Deserialize("""{ "type": "optimizedOut" }""", typeof(ScopeVariable), ConsumerJsonContext.Default);
        Assert.Equal(ScopeVariableUnavailableReason.OptimizedOut, Assert.IsType<ScopeVariable>(variable).UnavailableReason);
    }

    [JsonSerializable(typeof(ScopeVariable))]
    private sealed partial class ConsumerJsonContext : JsonSerializerContext
    {
    }
}
