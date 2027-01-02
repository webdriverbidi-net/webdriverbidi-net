namespace WebDriverBiDi.TestUtilities;

using System.Text.Json.Serialization;

/// <summary>
/// A consumer-defined command, as a custom module would declare it.
/// </summary>
public class CustomCommandParameters : CommandParameters<CustomCommandResult>
{
    public CustomCommandParameters(string input)
    {
        this.Input = input;
    }

    [JsonIgnore]
    public override string MethodName => "custom.command";

    [JsonPropertyName("input")]
    public string Input { get; set; }
}
