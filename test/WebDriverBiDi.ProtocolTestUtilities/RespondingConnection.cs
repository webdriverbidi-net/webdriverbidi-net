namespace WebDriverBiDi.TestUtilities;

using Newtonsoft.Json.Linq;

/// <summary>
/// Creates connections that answer every command with the same result, and reads what was sent to them.
/// </summary>
public static class RespondingConnection
{
    /// <summary>
    /// Creates a connection that answers every command with a result.
    /// </summary>
    /// <param name="resultJson">The JSON of the result.</param>
    /// <returns>The connection.</returns>
    public static TestWebSocketConnection Create(string resultJson)
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            await connection.RaiseDataReceivedEventAsync($$"""{"type":"success","id":{{e.SentCommandId}},"result":{{resultJson}}}""");
        });
        return connection;
    }

    /// <summary>
    /// Determines whether the last command sent through a connection has a method and parameters.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="method">The expected method of the command.</param>
    /// <param name="parametersJson">The JSON of the expected parameters of the command.</param>
    /// <returns><see langword="true"/> if the last command has the method and parameters.</returns>
    public static bool HasSent(this TestWebSocketConnection connection, string method, string parametersJson)
    {
        if (connection.DataSent is null)
        {
            return false;
        }

        JObject sent = JObject.Parse(connection.DataSent);
        return (string?)sent["method"] == method && JToken.DeepEquals(sent["params"], JToken.Parse(parametersJson));
    }
}
