namespace WebDriverBiDi.TestUtilities;

using System.Collections.Concurrent;
using System.Text.Json.Serialization;

/// <summary>
/// A command result that runs an action of a test while it is deserialized.
/// </summary>
public record HookedResult : CommandResult
{
    private static readonly ConcurrentDictionary<string, Action> Hooks = [];

    private string value = string.Empty;

    /// <summary>
    /// Gets or sets the key of the action, which setting it runs.
    /// </summary>
    [JsonPropertyName("value")]
    public string Value
    {
        get => this.value;
        set
        {
            this.value = value;
            Hooks[value]();
        }
    }

    /// <summary>
    /// Adds an action to run.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>The value to send in the result, which is unique.</returns>
    public static string AddHook(Action action)
    {
        string key = Guid.NewGuid().ToString();
        Hooks[key] = action;
        return key;
    }
}
