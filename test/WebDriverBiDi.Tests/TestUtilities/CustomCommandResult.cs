namespace WebDriverBiDi.TestUtilities;

using System.Text.Json.Serialization;

/// <summary>
/// The result of the consumer-defined command.
/// </summary>
public record CustomCommandResult : CommandResult
{
    [JsonIgnore]
    public override bool IsError => false;

    [JsonPropertyName("output")]
    public string? Output { get; set; }
}
