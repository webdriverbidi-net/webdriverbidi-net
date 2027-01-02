namespace WebDriverBiDi.TestUtilities;

using System.Text.Json.Serialization;

/// <summary>
/// The consumer's source-generated context, registering the parameters type and the closed
/// generic response wrapper, as the AOT compatibility guide prescribes.
/// </summary>
[JsonSerializable(typeof(CustomCommandParameters))]
[JsonSerializable(typeof(CustomCommandResult))]
internal partial class CustomCommandJsonContext : JsonSerializerContext
{
}
