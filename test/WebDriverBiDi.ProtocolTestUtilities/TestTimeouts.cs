namespace WebDriverBiDi.TestUtilities;

/// <summary>
/// Timeouts shared by the tests.
/// </summary>
public static class TestTimeouts
{
    /// <summary>
    /// Gets the bound for a real-time wait that is expected to end when the signal it waits for arrives.
    /// </summary>
    /// <remarks>
    /// A safety bound, not a timing expectation: it only turns a hang into a failure, and costs nothing when the
    /// test passes. It is deliberately far longer than any plausible delay, because a tight bound on real time
    /// fails correct code on a slow or loaded CI machine: a 250 ms bound once did, and 5-second bounds have under
    /// heavy load. A timeout the test expects to elapse belongs on a virtual clock instead.
    /// </remarks>
    public static TimeSpan SafetyBound { get; } = TimeSpan.FromSeconds(30);
}
