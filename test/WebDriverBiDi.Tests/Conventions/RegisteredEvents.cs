namespace WebDriverBiDi.Conventions;

using System.Collections;
using System.Reflection;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// The events that the modules of the library, and of the browser-specific packages, register with a transport.
/// </summary>
/// <remarks>
/// Reading the transport's registries, rather than listing the types by hand, means that the convention tests check an
/// event added later without being changed.
/// </remarks>
internal static class RegisteredEvents
{
    /// <summary>
    /// Gets the payload type of every registration, whether it is of one event name or of a prefix that many share.
    /// </summary>
    /// <returns>The payload types, one for each registration.</returns>
    public static IReadOnlyList<Type> GetPayloadTypes()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        LibraryAssemblies.CreateBrowserSpecificModules(new BiDiDriver(TimeSpan.FromSeconds(1), transport));

        IDictionary? registry = GetField(transport, "eventMessageTypes") as IDictionary;
        Assert.NotNull(registry);

        // A floor rather than an inventory, so registering another event does not break it. It fails if
        // the registry walk reaches nothing — a renamed field, or a driver that registers no events —
        // which would otherwise let a convention pass vacuously.
        Assert.True(registry.Count >= 30, $"The event payload sweep found only {registry.Count} registered events; the walk is broken.");

        object? prefixMap = GetField(transport, "eventMessagePrefixTypes");
        IEnumerable? prefixEntries = GetField(prefixMap, "entries") as IEnumerable;
        Assert.NotNull(prefixEntries);
        List<object> prefixRegistrations = [.. prefixEntries.Cast<object>().Select(entry => entry.GetType().GetProperty("Value")?.GetValue(entry)).OfType<object>()];
        Assert.NotEmpty(prefixRegistrations);

        return [.. registry.Values.Cast<object>().Concat(prefixRegistrations).Select(GetPayloadType)];
    }

    private static object? GetField(object? owner, string name)
    {
        return owner?.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(owner);
    }

    private static Type GetPayloadType(object registration)
    {
        Type? messageType = registration.GetType().GetProperty("EventMessageType")?.GetValue(registration) as Type;
        Assert.NotNull(messageType);
        return messageType.GetGenericArguments()[0];
    }
}
