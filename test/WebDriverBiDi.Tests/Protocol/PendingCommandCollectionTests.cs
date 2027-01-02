namespace WebDriverBiDi.Protocol;

using TestUtilities;

public class PendingCommandCollectionTests
{
    [Fact]
    public void TestCanAddCommand()
    {
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new();
        Assert.Equal(0, collection.PendingCommandCount);

        collection.AddPendingCommand(testCommand);
        Assert.Equal(1, collection.PendingCommandCount);
        Assert.True(collection.RemovePendingCommand(1, out Command? removedCommand));
        Assert.Equal("module.command", removedCommand.CommandName);
    }

    [Fact]
    public void TestCanRemoveCommand()
    {
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(testCommand);

        Assert.True(collection.RemovePendingCommand(1, out Command? removedCommand));
        Assert.Equal("module.command", removedCommand.CommandName);
    }

    [Fact]
    public void TestCanEndAllPendingCommandsByCancelingThem()
    {
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(testCommand);
        collection.Close();
        collection.EndPendingCommands(new HashSet<long>(), command => command.Cancel());
        Assert.Equal(0, collection.PendingCommandCount);
    }

    [Fact]
    public void TestCanGetCommandWithoutRemovingIt()
    {
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(testCommand);

        Assert.True(collection.TryGetPendingCommand(1, out Command? foundCommand));
        Assert.Same(testCommand, foundCommand);
        Assert.Equal(1, collection.PendingCommandCount);
        Assert.False(collection.TryGetPendingCommand(2, out _));
    }

    [Fact]
    public void TestCanAttemptToRemoveNonExistentCommand()
    {
        PendingCommandCollection collection = new();
        Assert.False(collection.RemovePendingCommand(1, out Command? removedCommand));
    }

    [Fact]
    public void TestCannotAddCommandToClosedCollection()
    {
        PendingCommandCollection collection = new();
        collection.Close();
        Assert.Equal("Cannot add command; pending command collection is closed", Assert.ThrowsAny<WebDriverBiDiException>(() => collection.AddPendingCommand(new Command(1, new TestCommandParameters("test.command")))).Message);
    }

    [Fact]
    public void TestCannotAddCommandWithDuplicateId()
    {
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(testCommand);
        Assert.Equal("Could not add command with id 1, as id already exists", Assert.ThrowsAny<WebDriverBiDiException>(() => collection.AddPendingCommand(new Command(1, new TestCommandParameters("test.command")))).Message);
    }

    [Fact]
    public void TestCanRemoveCommandFromClosedCollection()
    {
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(testCommand);
        collection.Close();
        Assert.Equal(1, collection.PendingCommandCount);
        Assert.True(collection.RemovePendingCommand(1, out Command? removedCommand));
        Assert.Equal("module.command", removedCommand.CommandName);
    }

    [Fact]
    public void TestCanEndAllPendingCommandsWithAnException()
    {
        Command testCommand1 = new(1, new TestCommandParameters("module.command1"));
        Command testCommand2 = new(2, new TestCommandParameters("module.command2"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(testCommand1);
        collection.AddPendingCommand(testCommand2);
        collection.Close();

        collection.EndPendingCommands(new HashSet<long>(), command => command.SetException(new Exception("connection lost")));
        Assert.Equal(0, collection.PendingCommandCount);
        Assert.Equal("connection lost", testCommand1.ThrownException?.Message);
        Assert.Equal("connection lost", testCommand2.ThrownException?.Message);

        Assert.Equal(2, collection.TrackedCanceledCommandCount);
    }

    [Fact]
    public void TestCanEndPendingCommandsWithAnExceptionExceptThoseSpecified()
    {
        Command failedCommand = new(1, new TestCommandParameters("module.command1"));
        Command excludedCommand = new(2, new TestCommandParameters("module.command2"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(failedCommand);
        collection.AddPendingCommand(excludedCommand);
        collection.Close();

        collection.EndPendingCommands(new HashSet<long> { 2 }, command => command.SetException(new Exception("connection lost")));
        Assert.Equal("connection lost", failedCommand.ThrownException?.Message);
        Assert.Null(excludedCommand.ThrownException);
        Assert.Equal(1, collection.PendingCommandCount);
        Assert.True(collection.RemovePendingCommand(2, out Command? removedCommand));
        Assert.Same(excludedCommand, removedCommand);
    }

    [Fact]
    public void TestCannotEndPendingCommandsUnlessClosed()
    {
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(testCommand);
        Assert.Equal("Cannot end commands while the collection can accept new ones; close it with Close first", Assert.ThrowsAny<InvalidOperationException>(() => collection.EndPendingCommands(new HashSet<long>(), command => command.SetException(new Exception("connection lost")))).Message);
    }

    [Fact]
    public void TestIsAcceptingCommandsPropertyHasCorrectValue()
    {
        PendingCommandCollection collection = new();
        Assert.True(collection.IsAcceptingCommands);
        collection.Close();
        Assert.False(collection.IsAcceptingCommands);
    }

    [Fact]
    public void TestCancelingACommandDoesNotRemoveADifferentCommandWithTheSameId()
    {
        // Only the instance being canceled is removed and remembered. Another command pending under the same ID is
        // left pending, and is not recognized as canceled when its response arrives.
        PendingCommandCollection collection = new();
        Command pendingCommand = new(1, new TestCommandParameters("module.command"));
        Command otherCommand = new(1, new TestCommandParameters("module.command"));
        collection.AddPendingCommand(pendingCommand);

        bool canceled = collection.CancelPendingCommand(otherCommand, CommandCancellationReason.Canceled);

        Assert.True(canceled);
        Assert.True(otherCommand.IsCanceled);
        Assert.False(pendingCommand.IsCanceled);
        Assert.Equal(1, collection.PendingCommandCount);
        Assert.Equal(0, collection.TrackedCanceledCommandCount);
        Assert.True(collection.RemovePendingCommand(1, out Command? removedCommand));
        Assert.Same(pendingCommand, removedCommand);
    }

    [Fact]
    public void TestDefaultCanceledCommandTrackingCapacity()
    {
        PendingCommandCollection collection = new();
        Assert.Equal(PendingCommandCollection.DefaultMaxTrackedCanceledCommands, collection.MaxTrackedCanceledCommands);
        Assert.Equal(1024u, collection.MaxTrackedCanceledCommands);
        Assert.Equal(0, collection.TrackedCanceledCommandCount);
    }

    [Fact]
    public void TestCancelPendingCommandRemovesAndTracksCommand()
    {
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(testCommand);

        Assert.True(collection.CancelPendingCommand(testCommand, CommandCancellationReason.TimedOut));

        Assert.True(testCommand.IsCanceled);
        Assert.Equal(0, collection.PendingCommandCount);
        Assert.Equal(1, collection.TrackedCanceledCommandCount);
        Assert.False(collection.RemovePendingCommand(1, out _));

        Assert.True(collection.TryRemoveCanceledCommand(1, out CanceledCommandInfo? canceledCommand));
        Assert.Equal(1, canceledCommand.CommandId);
        Assert.Equal("module.command", canceledCommand.CommandName);
        Assert.Equal(testCommand.ResponseType, canceledCommand.ResponseType);
        Assert.Equal(CommandCancellationReason.TimedOut, canceledCommand.Reason);
        Assert.True(canceledCommand.TimeSinceCancellation >= TimeSpan.Zero);
    }

    [Fact]
    public void TestCancelPendingCommandForCompletedCommandThatIsNotPendingReportsNoCancellationAndDoesNotTrack()
    {
        // A command whose response has already been received (and so is no longer pending)
        // cannot be canceled, and can never produce a late response, so nothing is remembered.
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        testCommand.SetResult(new TestCommandResult());
        PendingCommandCollection collection = new();

        Assert.False(collection.CancelPendingCommand(testCommand, CommandCancellationReason.TimedOut));

        Assert.False(testCommand.IsCanceled);
        Assert.True(testCommand.TryGetResult(out _));
        Assert.Equal(0, collection.TrackedCanceledCommandCount);
        Assert.False(collection.TryRemoveCanceledCommand(1, out CanceledCommandInfo? canceledCommand));
        Assert.Null(canceledCommand);
    }

    [Fact]
    public void TestCancelPendingCommandReportsWhetherCancellationTookEffect()
    {
        // The return value reports the cancellation outcome, not whether the command was tracked:
        // a second cancellation of the same command finds nothing to cancel and returns false.
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(testCommand);

        Assert.True(collection.CancelPendingCommand(testCommand, CommandCancellationReason.Canceled));
        Assert.False(collection.CancelPendingCommand(testCommand, CommandCancellationReason.Canceled));
        Assert.Equal(1, collection.TrackedCanceledCommandCount);
    }

    [Fact]
    public void TestTryRemoveCanceledCommandIsOneShot()
    {
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(testCommand);
        collection.CancelPendingCommand(testCommand, CommandCancellationReason.Canceled);

        Assert.True(collection.TryRemoveCanceledCommand(1, out _));
        Assert.False(collection.TryRemoveCanceledCommand(1, out _));
        Assert.Equal(0, collection.TrackedCanceledCommandCount);
    }

    [Fact]
    public void TestCanceledCommandTrackingForgetsOldestBeyondCapacity()
    {
        PendingCommandCollection collection = new(2);
        for (long id = 1; id <= 3; id++)
        {
            Command testCommand = new(id, new TestCommandParameters("module.command"));
            collection.AddPendingCommand(testCommand);
            collection.CancelPendingCommand(testCommand, CommandCancellationReason.Canceled);
        }

        Assert.Equal(2, collection.TrackedCanceledCommandCount);
        Assert.False(collection.TryRemoveCanceledCommand(1, out _));
        Assert.True(collection.TryRemoveCanceledCommand(2, out _));
        Assert.True(collection.TryRemoveCanceledCommand(3, out _));
    }

    [Fact]
    public void TestCanceledCommandTrackingEvictsConsumedIdWithoutForgettingTrackedCommand()
    {
        // A consumed ID stays in the eviction order until it reaches the front. Evicting it removes nothing, and
        // must not be made up for by forgetting a command that is still tracked.
        PendingCommandCollection collection = new(2);
        Command first = new(1, new TestCommandParameters("module.command"));
        Command second = new(2, new TestCommandParameters("module.command"));
        Command third = new(3, new TestCommandParameters("module.command"));
        collection.AddPendingCommand(first);
        collection.AddPendingCommand(second);
        collection.AddPendingCommand(third);

        collection.CancelPendingCommand(first, CommandCancellationReason.Canceled);
        collection.CancelPendingCommand(second, CommandCancellationReason.Canceled);
        Assert.True(collection.TryRemoveCanceledCommand(1, out _));
        collection.CancelPendingCommand(third, CommandCancellationReason.Canceled);

        Assert.Equal(2, collection.TrackedCanceledCommandCount);
        Assert.True(collection.TryRemoveCanceledCommand(2, out _));
        Assert.True(collection.TryRemoveCanceledCommand(3, out _));
    }

    [Fact]
    public void TestCanceledCommandTrackingForgetsByCancellationOrderEvenBelowCapacity()
    {
        // The capacity is a window over recent cancellations. A consumed ID keeps its place in that window, so the
        // oldest command is forgotten when a new cancellation pushes it out, even though only two commands, within
        // a capacity of two, would otherwise be remembered.
        PendingCommandCollection collection = new(2);
        Command first = new(1, new TestCommandParameters("module.command"));
        Command second = new(2, new TestCommandParameters("module.command"));
        Command third = new(3, new TestCommandParameters("module.command"));
        collection.AddPendingCommand(first);
        collection.AddPendingCommand(second);
        collection.AddPendingCommand(third);

        collection.CancelPendingCommand(first, CommandCancellationReason.Canceled);
        collection.CancelPendingCommand(second, CommandCancellationReason.Canceled);
        Assert.True(collection.TryRemoveCanceledCommand(2, out _));
        collection.CancelPendingCommand(third, CommandCancellationReason.Canceled);

        Assert.Equal(1, collection.TrackedCanceledCommandCount);
        Assert.False(collection.TryRemoveCanceledCommand(1, out _));
        Assert.True(collection.TryRemoveCanceledCommand(3, out _));
    }

    [Fact]
    public void TestZeroCapacityDisablesCanceledCommandTracking()
    {
        Command testCommand = new(1, new TestCommandParameters("module.command"));
        PendingCommandCollection collection = new(0);
        collection.AddPendingCommand(testCommand);

        Assert.True(collection.CancelPendingCommand(testCommand, CommandCancellationReason.Canceled));

        Assert.True(testCommand.IsCanceled);
        Assert.Equal(0, collection.TrackedCanceledCommandCount);
        Assert.False(collection.TryRemoveCanceledCommand(1, out _));
    }

    [Fact]
    public void TestEndedCommandsAreTrackedWithConnectionClosedReason()
    {
        Command first = new(1, new TestCommandParameters("module.first"));
        Command second = new(2, new TestCommandParameters("module.second"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(first);
        collection.AddPendingCommand(second);
        collection.Close();

        collection.EndPendingCommands(new HashSet<long>(), command => command.Cancel());

        Assert.True(first.IsCanceled);
        Assert.True(second.IsCanceled);
        Assert.Equal(0, collection.PendingCommandCount);
        Assert.Equal(2, collection.TrackedCanceledCommandCount);
        Assert.True(collection.TryRemoveCanceledCommand(2, out CanceledCommandInfo? canceledCommand));
        Assert.Equal("module.second", canceledCommand.CommandName);
        Assert.Equal(CommandCancellationReason.ConnectionClosed, canceledCommand.Reason);
    }

    [Fact]
    public void TestCanCancelPendingCommandsExceptThoseSpecified()
    {
        Command clearedCommand = new(1, new TestCommandParameters("module.command1"));
        Command excludedCommand = new(2, new TestCommandParameters("module.command2"));
        PendingCommandCollection collection = new();
        collection.AddPendingCommand(clearedCommand);
        collection.AddPendingCommand(excludedCommand);
        collection.Close();

        collection.EndPendingCommands(new HashSet<long> { 2 }, command => command.Cancel());

        Assert.True(clearedCommand.IsCanceled);
        Assert.True(collection.TryRemoveCanceledCommand(1, out CanceledCommandInfo? canceledCommand));
        Assert.Equal(CommandCancellationReason.ConnectionClosed, canceledCommand.Reason);
        Assert.False(excludedCommand.IsCanceled);
        Assert.False(collection.TryRemoveCanceledCommand(2, out _));
        Assert.Equal(1, collection.PendingCommandCount);
        Assert.True(collection.RemovePendingCommand(2, out Command? removedCommand));
        Assert.Same(excludedCommand, removedCommand);
    }
}
