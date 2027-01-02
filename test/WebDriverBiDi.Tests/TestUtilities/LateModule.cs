namespace WebDriverBiDi.TestUtilities;

internal sealed class LateModule : Module
{
    private readonly ObservableEventSource<TestEventArgs> eventSource = new("protocol.event");

    public LateModule(IBiDiModuleHost driver)
        : base(driver)
    {
    }

    public ObservableEvent<TestEventArgs> OnCustomEvent => this.eventSource.Event;

    public override string ModuleName => "late";

    public void Register() => this.RegisterObservableEvent(this.eventSource);
}
