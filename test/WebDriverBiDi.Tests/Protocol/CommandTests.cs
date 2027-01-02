namespace WebDriverBiDi.Protocol;

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json.Linq;
using WebDriverBiDi.TestUtilities;

public class CommandTests
{
    [Fact]
    public async Task TestCanSerializeCommand()
    {
        string commandName = "module.command";
        Dictionary<string, object?> expectedCommandParameters = new()
        {
            { "parameterName", "parameterValue" },
            { "overflowParameterName", "overflowParameterValue" },
        };
        Dictionary<string, object?> expected = new()
        {
            { "id", 1 },
            { "method", commandName },
            { "params", expectedCommandParameters },
            { "additionalCommandProperty", "additionalCommandPropertyValue" },
        };

        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        commandParams.AdditionalData["overflowParameterName"] = "overflowParameterValue";

        Command command = new(1, commandParams);
        command.AdditionalCommandProperties["additionalCommandProperty"] = "additionalCommandPropertyValue";
        string json = JsonSerializer.Serialize(command);
        Dictionary<string, object?> dataValue = JObject.Parse(json).ToParsedDictionary();
        Assert.Equivalent(expected, dataValue, strict: true);
    }

    [Fact]
    public async Task TestCannotDeserializeCommand()
    {
        string json = """
                      {
                        "id": 1,
                        "method": "module.command",
                        "params": {
                          "paramName": "paramValue"
                        }
                      }
                      """;
        Assert.ThrowsAny<NotSupportedException>(() => JsonSerializer.Deserialize<Command>(json));
    }

    [Fact]
    public async Task TestCommandResultType()
    {
        string commandName = "module.command";
        Dictionary<string, object?> expectedCommandParameters = new()
        {
            { "parameterName", "parameterValue" },
        };
        Dictionary<string, object?> expected = new()
        {
            { "id", 1 },
            { "method", commandName },
            { "params", expectedCommandParameters },
            { "overflowParameterName", "overflowParameterValue" },
        };

        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        commandParams.AdditionalData["overflowParameterName"] = "overflowParameterValue";

        Command command = new(1, commandParams);
        Assert.Equal(typeof(CommandResponseMessage<TestCommandResult>), command.ResponseType);
    }

    [Fact]
    public async Task TestCommandResult()
    {
        string commandName = "module.command";
        Dictionary<string, object?> expectedCommandParameters = new()
        {
            { "parameterName", "parameterValue" },
        };
        Dictionary<string, object?> expected = new()
        {
            { "id", 1 },
            { "method", commandName },
            { "params", expectedCommandParameters },
            { "overflowParameterName", "overflowParameterValue" },
        };

        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        commandParams.AdditionalData["overflowParameterName"] = "overflowParameterValue";

        Command command = new(1, commandParams);
        bool hasResult = command.TryGetResult(out CommandResult? commandResult);
        Assert.False(hasResult);
        Assert.Null(commandResult);
        Assert.Null(command.ThrownException);
        TestCommandResult result = new();
        command.SetResult(result);
        await command.WaitForCompletionAsync(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        hasResult = command.TryGetResult(out commandResult);
        Assert.True(hasResult);
        Assert.NotNull(commandResult);
        Assert.IsType<TestCommandResult>(commandResult);
        Assert.Null(command.ThrownException);
        Assert.Equal(result with { }, commandResult);
    }

    [Fact]
    public async Task TestCommandThrownException()
    {
        string commandName = "module.command";
        Dictionary<string, object?> expectedCommandParameters = new()
        {
            { "parameterName", "parameterValue" },
        };
        Dictionary<string, object?> expected = new()
        {
            { "id", 1 },
            { "method", commandName },
            { "params", expectedCommandParameters },
            { "overflowParameterName", "overflowParameterValue" },
        };

        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        commandParams.AdditionalData["overflowParameterName"] = "overflowParameterValue";

        Command command = new(1, commandParams);
        bool hasResult = command.TryGetResult(out CommandResult? commandResult);
        Assert.False(hasResult);
        Assert.Null(commandResult);
        Assert.Null(command.ThrownException);
        command.SetException(new WebDriverBiDiException("test exception"));
        await command.WaitForCompletionAsync(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        hasResult = command.TryGetResult(out commandResult);
        Assert.False(hasResult);
        Assert.Null(commandResult);
        Assert.NotNull(command.ThrownException);
        Assert.IsType<WebDriverBiDiException>(command.ThrownException);
        WebDriverBiDiException? thrownException = command.ThrownException as WebDriverBiDiException;
        Assert.NotNull(thrownException);
        Assert.Equal("test exception", thrownException.Message);
    }

    [Fact]
    public async Task TestCommandCancel()
    {
        string commandName = "module.command";
        Dictionary<string, object?> expectedCommandParameters = new()
        {
            { "parameterName", "parameterValue" },
        };
        Dictionary<string, object?> expected = new()
        {
            { "id", 1 },
            { "method", commandName },
            { "params", expectedCommandParameters },
            { "overflowParameterName", "overflowParameterValue" },
        };

        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        commandParams.AdditionalData["overflowParameterName"] = "overflowParameterValue";

        Command command = new(1, commandParams);
        bool hasResult = command.TryGetResult(out CommandResult? commandResult);
        Assert.False(hasResult);
        Assert.Null(commandResult);
        Assert.Null(command.ThrownException);
        Assert.False(command.IsCanceled);
        command.Cancel();
        await command.WaitForCompletionAsync(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        hasResult = command.TryGetResult(out commandResult);
        Assert.False(hasResult);
        Assert.Null(commandResult);
        Assert.Null(command.ThrownException);
        Assert.True(command.IsCanceled);
    }

    [Fact]
    public async Task TestSetExceptionFaultsCommand()
    {
        string commandName = "module.command";
        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        Command command = new(1, commandParams);

        command.SetException(new WebDriverBiDiException("custom fault message"));
        await command.WaitForCompletionAsync(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);

        bool hasResult = command.TryGetResult(out CommandResult? commandResult);
        Assert.False(hasResult);
        Assert.Null(commandResult);
        Assert.NotNull(command.ThrownException);
        Assert.IsType<WebDriverBiDiException>(command.ThrownException);
        Assert.Equal("custom fault message", command.ThrownException.Message);
        Assert.False(command.IsCanceled);
    }

    [Fact]
    public async Task TestWaitForCompletionReturnsFalseOnTimeout()
    {
        TestCommandParameters commandParams = new TestCommandParameters("module.command");
        FakeTimeProvider timeProvider = new();
        Command command = new(1, commandParams, timeProvider);

        // The wait arms its timer against the provider before its first suspension, so advancing
        // afterwards elapses the timeout without any real time passing.
        TimeSpan timeout = TimeSpan.FromSeconds(10);
        Task<bool> waitTask = command.WaitForCompletionAsync(timeout, TestContext.Current.CancellationToken);
        timeProvider.Advance(timeout + TimeSpan.FromMilliseconds(1));
        bool completed = await waitTask;
        bool hasResult = command.TryGetResult(out CommandResult? commandResult);

        Assert.False(completed);
        Assert.False(hasResult);
        Assert.Null(commandResult);
        Assert.Null(command.ThrownException);
        Assert.False(command.IsCanceled);
    }

    [Fact]
    public void TestCannotCreateCommandWithNullTimeProvider()
    {
        Assert.Throws<ArgumentNullException>(() => new Command(1, new TestCommandParameters("module.command"), null!));
    }

    [Fact]
    public async Task TestWaitForCompletionAsyncWithTimeoutExceedingMaximumThrows()
    {
        Command command = new(1, new TestCommandParameters("module.command"));
        ArgumentOutOfRangeException exception = await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(async () => await command.WaitForCompletionAsync(TimeSpan.MaxValue, TestContext.Current.CancellationToken));
        Assert.Equal("timeout", exception.ParamName);
        Assert.Contains("no greater than", exception.Message);
    }

    [Fact]
    public async Task TestWaitForCompletionAsyncWithNegativeTimeoutThrows()
    {
        Command command = new(1, new TestCommandParameters("module.command"));
        ArgumentOutOfRangeException exception = await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(async () => await command.WaitForCompletionAsync(TimeSpan.FromSeconds(-1), TestContext.Current.CancellationToken));
        Assert.Equal("timeout", exception.ParamName);
    }

    [Fact]
    public async Task TestWaitForCompletionAsyncWithMaximumTimeoutCompletes()
    {
        Command command = new(1, new TestCommandParameters("module.command"));
        Task<bool> waitTask = command.WaitForCompletionAsync(TimeSpan.FromMilliseconds(uint.MaxValue - 1), TestContext.Current.CancellationToken);
        command.SetResult(new TestCommandResult());
        Assert.True(await waitTask);
    }

    [Fact]
    public async Task TestWaitForCompletionAsyncWithInfiniteTimeoutCompletes()
    {
        Command command = new(1, new TestCommandParameters("module.command"));
        Task<bool> waitTask = command.WaitForCompletionAsync(Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);
        command.SetResult(new TestCommandResult());
        Assert.True(await waitTask);
    }

    [Fact]
    public async Task TestSettingResultAfterAlreadyCompletedDoesNotThrow()
    {
        string commandName = "module.command";
        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        Command command = new(1, commandParams);

        TestCommandResult firstResult = new();
        command.SetResult(firstResult);
        await command.WaitForCompletionAsync(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);

        command.SetResult(new TestCommandResult());
        bool hasResult = command.TryGetResult(out CommandResult? commandResult);
        Assert.True(hasResult);
        Assert.Equal(firstResult with { }, commandResult);
    }

    [Fact]
    public async Task TestSetExceptionAfterAlreadyCompletedDoesNotThrow()
    {
        string commandName = "module.command";
        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        Command command = new(1, commandParams);

        TestCommandResult result = new();
        command.SetResult(result);
        await command.WaitForCompletionAsync(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);

        command.SetException(new WebDriverBiDiException("late exception"));
        bool hasResult = command.TryGetResult(out CommandResult? commandResult);
        Assert.True(hasResult);
        Assert.NotNull(commandResult);
        Assert.Null(command.ThrownException);
    }

    [Fact]
    public async Task TestCancelAfterAlreadyCompletedDoesNotThrow()
    {
        string commandName = "module.command";
        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        Command command = new(1, commandParams);

        TestCommandResult result = new();
        command.SetResult(result);
        await command.WaitForCompletionAsync(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);

        command.Cancel();
        bool hasResult = command.TryGetResult(out CommandResult? commandResult);
        Assert.True(hasResult);
        Assert.NotNull(commandResult);
        Assert.False(command.IsCanceled);
    }

    [Fact]
    public async Task TestSetResultAfterCancelDoesNotThrow()
    {
        string commandName = "module.command";
        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        Command command = new(1, commandParams);

        command.Cancel();
        await command.WaitForCompletionAsync(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);

        command.SetResult(new TestCommandResult());
        bool hasResult = command.TryGetResult(out CommandResult? commandResult);
        Assert.False(hasResult);
        Assert.Null(commandResult);
        Assert.True(command.IsCanceled);
    }

    [Fact]
    public async Task TestSetExceptionAfterCancelDoesNotThrow()
    {
        string commandName = "module.command";
        TestCommandParameters commandParams = new TestCommandParameters(commandName);
        Command command = new(1, commandParams);

        command.Cancel();
        await command.WaitForCompletionAsync(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);

        command.SetException(new WebDriverBiDiException("late exception"));
        Assert.Null(command.ThrownException);
        Assert.True(command.IsCanceled);
    }

    [Fact]
    public async Task TestWaitForCompletionReturnsTrueWhenCompletedBeforeCancellation()
    {
        TestCommandParameters commandParams = new TestCommandParameters("module.command");
        Command command = new(1, commandParams);

        command.SetResult(new TestCommandResult());
        using CancellationTokenSource cts = new();

        bool completed = await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, cts.Token);
        Assert.True(completed);
    }

    [Fact]
    public async Task TestWaitForCompletionThrowsWhenCancellationTokenIsCanceled()
    {
        TestCommandParameters commandParams = new TestCommandParameters("module.command");
        Command command = new(1, commandParams);

        using CancellationTokenSource cts = new();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, cts.Token));
    }

    [Fact]
    public async Task TestWaitForCompletionThrowsWhenCancellationTokenIsCanceledDuringWait()
    {
        TestCommandParameters commandParams = new TestCommandParameters("module.command");
        Command command = new(1, commandParams);

        FakeTimeProvider timeProvider = new();
        using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(50), timeProvider);
        timeProvider.Advance(TimeSpan.FromSeconds(1));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, cts.Token));
    }

    [Fact]
    public async Task TestWaitForCompletionThrowsWhenCancellationTokenIsCanceledAfterWaitBegins()
    {
        // The token is canceled while the wait is provably suspended, rather than before the call, so the
        // cancellation is observed by the wait itself and not only by a check made on entry.
        Command command = new(1, new TestCommandParameters("module.command"), new FakeTimeProvider());
        using CancellationTokenSource cts = new();

        Task<bool> waitTask = command.WaitForCompletionAsync(TestTimeouts.SafetyBound, cts.Token);
        Assert.False(waitTask.IsCompleted);
        cts.Cancel();

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waitTask);
        Assert.Equal(cts.Token, exception.CancellationToken);
        Assert.False(command.IsCanceled);
    }

    [Fact]
    public async Task TestWaitForCompletionReturnsTrueWhenCommandCompletesAsCallerCancels()
    {
        // The caller's cancellation ends the wait, and the command completes before that outcome is examined. In
        // normal operation the thread pool decides that order, so the wait is replaced to fix it.
        using CancellationTokenSource callerTokenSource = new();
        TestCommand command = new(1, new TestCommandParameters("module.command"))
        {
            OutcomeWaitHandler = (waitingCommand, cancellationToken) =>
            {
                callerTokenSource.Cancel();
                waitingCommand.SetResult(new TestCommandResult());
                return Task.FromCanceled(cancellationToken);
            },
        };

        Assert.True(await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, callerTokenSource.Token));
        Assert.True(command.TryGetResult(out _));
    }

    [Fact]
    public async Task TestWaitForCompletionReturnsTrueWhenCommandCompletesAsTimeoutElapses()
    {
        // The timeout ends the wait, and the command completes before that outcome is examined.
        TestCommand command = new(1, new TestCommandParameters("module.command"))
        {
            OutcomeWaitHandler = (waitingCommand, cancellationToken) =>
            {
                waitingCommand.SetResult(new TestCommandResult());
                return Task.FromException(new TimeoutException());
            },
        };

        Assert.True(await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.True(command.TryGetResult(out _));
    }

    [Fact]
    public async Task TestWaitForCompletionReturnsTrueWhenCommandFaultsDuringWait()
    {
        // A fault is a completion. The wait reports that the command finished, and the fault itself is read
        // from the command, exactly as for a command that faulted before the wait began; the wait must not
        // rethrow it.
        Command command = new(1, new TestCommandParameters("module.command"), new FakeTimeProvider());
        using CancellationTokenSource cts = new();

        Task<bool> waitTask = command.WaitForCompletionAsync(TestTimeouts.SafetyBound, cts.Token);
        Assert.False(waitTask.IsCompleted);
        command.SetException(new WebDriverBiDiException("fault during wait"));

        Assert.True(await waitTask);
        Assert.NotNull(command.ThrownException);
        Assert.Equal("fault during wait", command.ThrownException.Message);
    }

    [Fact]
    public async Task TestWaitForCompletionReturnsTrueWhenCommandIsCanceledDuringWait()
    {
        // The command's own cancellation (by the transport on disconnect, for example) is a completion, and
        // must not be confused with cancellation of the caller's token, which is not canceled here.
        Command command = new(1, new TestCommandParameters("module.command"), new FakeTimeProvider());
        using CancellationTokenSource cts = new();

        Task<bool> waitTask = command.WaitForCompletionAsync(TestTimeouts.SafetyBound, cts.Token);
        Assert.False(waitTask.IsCompleted);
        command.Cancel();

        Assert.True(await waitTask);
        Assert.True(command.IsCanceled);
        Assert.False(cts.IsCancellationRequested);
    }

    [Fact]
    public async Task TestWaitForCompletionWithZeroTimeoutReturnsFalseForIncompleteCommand()
    {
        Command command = new(1, new TestCommandParameters("module.command"), new FakeTimeProvider());

        Assert.False(await command.WaitForCompletionAsync(TimeSpan.Zero, TestContext.Current.CancellationToken));
        Assert.False(command.TryGetResult(out _));
    }

    [Fact]
    public async Task TestWaitForCompletionWithZeroTimeoutReturnsTrueForCompletedCommand()
    {
        Command command = new(1, new TestCommandParameters("module.command"), new FakeTimeProvider());
        command.SetResult(new TestCommandResult());

        Assert.True(await command.WaitForCompletionAsync(TimeSpan.Zero, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TestCancelReportsWhetherCancellationTookEffect()
    {
        Command command = new(1, new TestCommandParameters("module.command"));
        Assert.True(command.Cancel());
        Assert.True(command.IsCanceled);

        // Already canceled: nothing left to cancel.
        Assert.False(command.Cancel());
        Assert.True(command.IsCanceled);
    }

    [Fact]
    public void TestCancelOnCompletedCommandLeavesResultIntact()
    {
        Command command = new(1, new TestCommandParameters("module.command"));
        command.SetResult(new TestCommandResult { Value = "done" });

        Assert.False(command.Cancel());
        Assert.False(command.IsCanceled);
        Assert.True(command.TryGetResult(out CommandResult? result));
        Assert.Equal("done", Assert.IsType<TestCommandResult>(result).Value);
    }

    [Fact]
    public async Task TestExceptionOfCommandNobodyWaitsForIsObserved()
    {
        using UnobservedTaskExceptionMonitor monitor = new("abandoned command failure");

        WeakReference<Command> weakCommand = FailAbandonedCommand();

        Assert.True(await UnobservedTaskExceptionMonitor.CollectAsync(weakCommand), "The command was not collected, so the check below would prove nothing.");
        Assert.False(monitor.Raised, monitor.Exception?.ToString());

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference<Command> FailAbandonedCommand()
        {
            Command command = new(1, new TestCommandParameters("module.command"));
            Assert.True(command.SetException(new WebDriverBiDiException("abandoned command failure")));
            return new WeakReference<Command>(command);
        }
    }

    [Fact]
    public void TestElapsedMillisecondsIsZeroBeforeTheCommandIsSent()
    {
        // Timing starts when a Transport sends the command; a command that has never been sent has no
        // interval to report.
        Command command = new(1, new TestCommandParameters("module.command"));
        Assert.Equal(0, command.ElapsedMilliseconds);
    }

    [Fact]
    public void TestElapsedMillisecondsIsZeroWhenTimingNeverStarted()
    {
        // Reading it more than once still reports zero: there is no start timestamp to measure from,
        // and nothing about reading the property starts one.
        Command command = new(1, new TestCommandParameters("module.command"));
        Assert.Equal(0, command.ElapsedMilliseconds);
        Assert.Equal(0, command.ElapsedMilliseconds);
    }

    [Fact]
    public async Task TestElapsedMillisecondsRunsWhileTheCommandIsInFlight()
    {
        // The remote end never answers, so the command stays pending and its timing stays running.
        // A running command reports the interval live rather than the frozen value a completed one has.
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        TestCommandParameters commandParameters = new("module.command");
        Command command = await transport.SendCommandAsync(commandParameters, TestContext.Current.CancellationToken);

        // Timing started before the command was sent, so it reports at least the time measured from here. No upper
        // limit is asserted, so the test does not depend on how long the machine takes.
        await WaitForElapsedTimeAsync(TimeSpan.FromMilliseconds(50));
        Assert.False(command.TryGetResult(out _));
        long firstReading = command.ElapsedMilliseconds;
        Assert.True(firstReading >= 50, $"The command reported {firstReading} ms after at least 50 ms.");

        await WaitForElapsedTimeAsync(TimeSpan.FromMilliseconds(50));
        long secondReading = command.ElapsedMilliseconds;
        Assert.True(secondReading >= firstReading + 50, $"The command reported {firstReading} ms, and then {secondReading} ms after at least another 50 ms.");
    }

    [Theory]
    [InlineData("""{ "type": "success", "id": 1, "result": { "value": "response value" } }""")]
    [InlineData("""{ "type": "error", "id": 1, "error": "unknown command", "message": "message" }""")]
    [InlineData("""{ "type": "error", "id": 1, "error": "unknown command" }""")]
    public async Task TestElapsedMillisecondsStopsWhenTheResponseArrives(string response)
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken);
        await WaitForElapsedTimeAsync(TimeSpan.FromMilliseconds(50));

        await connection.RaiseDataReceivedEventAsync(response);
        Assert.True(await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));

        long elapsedAtCompletion = command.ElapsedMilliseconds;
        Assert.True(elapsedAtCompletion >= 50, $"The command reported {elapsedAtCompletion} ms after at least 50 ms.");
        await WaitForElapsedTimeAsync(TimeSpan.FromMilliseconds(50));
        Assert.Equal(elapsedAtCompletion, command.ElapsedMilliseconds);
    }

    [Fact]
    public async Task TestACommandEndedByTheSessionSaysSo()
    {
        TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ScriptedConnection connection = new()
        {
            OnSend = (_, _) =>
            {
                sent.SetResult();
                return Task.CompletedTask;
            },
        };
        await using BiDiDriver driver = new(Timeout.InfiniteTimeSpan, new Transport(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        Task<TestCommandResult> commandTask = driver.ExecuteCommandAsync(new TestCommandParameters("module.command"), cancellationToken: TestContext.Current.CancellationToken);
        await sent.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        await driver.StopAsync(TestContext.Current.CancellationToken);

        WebDriverBiDiException exception = await Assert.ThrowsAnyAsync<WebDriverBiDiException>(() => commandTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.Contains("command module.command with id 1 ended", exception.Message);
    }

    [Fact]
    public void TestNullCommandParametersThrows()
    {
        Assert.Throws<ArgumentNullException>(() => new Command(1, null!));
    }

    private static async Task WaitForElapsedTimeAsync(TimeSpan elapsedTime)
    {
        // A delay can end slightly early, so the clock that commands are timed with decides.
        long startTimestamp = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(startTimestamp) < elapsedTime)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }
    }
}
