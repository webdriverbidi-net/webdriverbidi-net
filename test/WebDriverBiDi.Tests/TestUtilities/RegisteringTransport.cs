namespace WebDriverBiDi.TestUtilities;

using WebDriverBiDi.Protocol;

internal sealed class RegisteringTransport(Connection connection) : Transport(connection)
{
    public Action? BeforeRegistration { get; set; }

    public void RegisterEventMessageType(string eventName, Type type)
    {
        this.AddEventMessageType(eventName, type);
    }

    public override void RegisterEventMessage<T>(string eventName)
    {
        this.BeforeRegistration?.Invoke();
        base.RegisterEventMessage<T>(eventName);
    }

    public override void RegisterEventMessagePrefix<T>(string eventNamePrefix)
    {
        this.BeforeRegistration?.Invoke();
        base.RegisterEventMessagePrefix<T>(eventNamePrefix);
    }
}
