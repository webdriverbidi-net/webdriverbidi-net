// <copyright file="BiDiDriver032AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver032 analyzer.
/// </summary>
public class BiDiDriver032AnalyzerTests
{
    /// <summary>
    /// Tests that each way of adding an observer to OnDataReceived is reported on a connection the same body wraps in a
    /// transport, before or after the transport is constructed, and however the connection is written.
    /// </summary>
    /// <param name="statements">The statements, with the reported call marked.</param>
    /// <param name="methodName">The name of the reported call.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Transport transport = new(connection); {|#0:connection.OnDataReceived.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("{|#0:connection.OnDataReceived.AddDataCollector()|}; Transport transport = new((connection));", "AddDataCollector")]
    [InlineData("IDisposable subscription = {|#0:connection.OnDataReceived.ToObservable().Subscribe(new Sink())|}; Transport transport = new(connection!);", "Subscribe")]
    [InlineData("Transport transport = new((Connection)connection); connection?{|#0:.OnDataReceived.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("Transport transport = new(connection); {|#0:connection.OnDataReceived!.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("Transport transport = new(connection); connection.OnDataReceived?{|#0:.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("Transport transport = new(connection); {|#0:(connection.OnDataReceived).AddDataCollector()|};", "AddDataCollector")]
    [InlineData("Transport transport = new(connection); connection?.OnDataReceived?{|#0:.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("Transport transport = new(connection); connection.OnDataReceived.ToObservable()?{|#0:.Subscribe(new Sink())|};", "Subscribe")]
    [InlineData("Transport transport = new(connection); {|#0:connection.OnDataReceived.ToObservable()!.Subscribe(new Sink())|};", "Subscribe")]
    public async Task ObserverAddedToWrappedConnection_ReportsWarning(string statements, string methodName)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(WebSocketConnection connection)
                    {
                        {{statements}}
                    }
                }

                public class Sink : IObserver<ConnectionDataReceivedEventArgs>
                {
                    public void OnCompleted() { }
                    public void OnError(Exception error) { }
                    public void OnNext(ConnectionDataReceivedEventArgs value) { }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver032_ConnectionDataReceivedObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments(methodName, "connection");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver032_ConnectionDataReceivedObserverAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a connection held in a local, the usual way to create one, is recognized as wrapped.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObserverAddedToTheDataEventOfAWrappedLocalConnection_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        WebSocketConnection local = new();
                        Transport transport = new(local);
                        {|#0:local.OnDataReceived.AddObserver(e => { })|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver032_ConnectionDataReceivedObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("AddObserver", "local");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver032_ConnectionDataReceivedObserverAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests the code the rule leaves alone: a connection no transport in this body wraps, a transport given nothing or
    /// something other than a local or parameter, reads of the event that add no observer, a connection reached through
    /// more than one member or through <c>this</c>, and a same-named member of another type handed to a transport.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeThatAddsNoObserverToAWrappedConnection_NoDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly WebSocketConnection field = new();

                    public void Standalone(WebSocketConnection connection)
                    {
                        connection.OnDataReceived.AddObserver(e => { });
                    }

                    public void TestMethod(WebSocketConnection connection, WebSocketConnection other, Holder holder, Helper helper)
                    {
                        Transport unwrapped = new();
                        Transport fromCall = new(Create());
                        Transport fromField = new(this.field);
                        HelperTransport custom = new(connection, helper);
                        Uri unrelated = new("ws://localhost");

                        other.OnDataReceived.AddObserver(e => { });
                        this.field.OnDataReceived.AddObserver(e => { });
                        holder.Connection.OnDataReceived.AddObserver(e => { });
                        helper.OnDataReceived.AddObserver(e => { });
                        helper.OnDataReceivedField.AddObserver(e => { });

                        ObservableEvent<ConnectionDataReceivedEventArgs> read = connection.OnDataReceived;
                        int count = connection.OnDataReceived.CurrentObserverCount;
                        connection.OnDataReceived.RemoveObserver("id");
                        IObservable<ConnectionDataReceivedEventArgs> observable = connection.OnDataReceived.ToObservable();
                        string text = connection.OnDataReceived.ToObservable().ToString()!;
                        Func<IObserver<ConnectionDataReceivedEventArgs>, IDisposable> subscribe = connection.OnDataReceived.ToObservable().Subscribe;
                        string name = nameof(Connection.OnDataReceived);
                    }

                    private static WebSocketConnection Create() => new();
                }

                public class Holder
                {
                    public WebSocketConnection Connection { get; } = new();
                }

                public class Helper
                {
                    public ObservableEvent<ConnectionDataReceivedEventArgs> OnDataReceived => null!;

                    public ObservableEvent<ConnectionDataReceivedEventArgs> OnDataReceivedField = null!;
                }

                public class HelperTransport : Transport
                {
                    public HelperTransport(Connection connection, Helper helper)
                        : base(connection)
                    {
                    }
                }

                public class DerivedConnection : WebSocketConnection
                {
                    public void Observe(WebSocketConnection other)
                    {
                        Transport transport = new(other);
                        OnDataReceived.AddObserver(e => { });
                        ObservableEvent<ConnectionDataReceivedEventArgs> read = OnDataReceived;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver032_ConnectionDataReceivedObserverAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that an observer the transport cannot meet is not reported: released before the transport is constructed,
    /// on a path exclusive of the construction, or on a connection variable the body reassigns.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("using (connection.OnDataReceived.AddObserver(e => { })) { } Transport transport = new(connection);")]
    [InlineData("using (EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { })) { } Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); observer.Dispose(); Transport transport = new(connection);")]
    [InlineData("{ using EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); } Transport transport = new(connection);")]
    [InlineData("if (flag) { connection.OnDataReceived.AddObserver(e => { }); } else { Transport transport = new(connection); }")]
    [InlineData("switch (flag) { case true: connection.OnDataReceived.AddObserver(e => { }); break; default: Transport transport = new(connection); break; }")]
    [InlineData("object chosen = flag ? connection.OnDataReceived.AddObserver(e => { }) : new Transport(connection);")]
    [InlineData("object chosen = flag switch { true => connection.OnDataReceived.AddObserver(e => { }), _ => new Transport(connection) };")]
    [InlineData("if (flag) { connection.OnDataReceived.AddObserver(e => { }); return; } Transport transport = new(connection);")]
    [InlineData("if (flag) { Transport transport = new(connection); return; } connection.OnDataReceived.AddObserver(e => { });")]
    [InlineData("if (flag) { connection.OnDataReceived.AddObserver(e => { }); throw new InvalidOperationException(); } Transport transport = new(connection);")]
    [InlineData("switch (flag) { case true: connection.OnDataReceived.AddObserver(e => { }); return; } Transport transport = new(connection);")]
    [InlineData("try { Run(); } catch (InvalidOperationException) { connection.OnDataReceived.AddObserver(e => { }); } catch (Exception) { Transport transport = new(connection); }")]
    [InlineData("connection.OnDataReceived.AddObserver(e => { }); connection = new WebSocketConnection(); Transport transport = new(connection);")]
    [InlineData("while (true) { if (flag) { Transport transport = new(connection); break; } connection.OnDataReceived.AddObserver(e => { }); flag = true; }")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer; observer = connection.OnDataReceived.AddObserver(e => { }); observer.Dispose(); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer; if (flag) { observer = connection.OnDataReceived.AddObserver(e => { }); observer.Unobserve(); } Transport transport = new(connection);")]
    [InlineData("connection.OnDataReceived.AddObserver(e => { }).Dispose(); Transport transport = new(connection);")]
    [InlineData("(connection.OnDataReceived.AddObserver(e => { }))!.Dispose(); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); connection.OnDataReceived.RemoveObserver(observer.Id); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer; observer = connection.OnDataReceived.AddObserver(e => { }); connection.OnDataReceived.RemoveObserver(observer!.Id); Transport transport = new(connection);")]
    [InlineData("using (System.IO.MemoryStream scope = new()) { EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); observer.Dispose(); } Transport transport = new(connection);")]
    public async Task ObserverTheTransportCannotMeet_ReportsNothing(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver032_ConnectionDataReceivedObserverAnalyzer>(CreateCoexistenceTestCode(statements));
    }

    /// <summary>
    /// Tests that an observer the transport can meet is reported: released only after the construction, guarded by a
    /// condition the construction follows, in a try block whose catch constructs the transport, or held for the rest
    /// of the block.
    /// </summary>
    /// <param name="statements">The statements, with the reported call marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer; EventObserver<ConnectionDataReceivedEventArgs> other = new WebSocketConnection().OnDataReceived.AddObserver(e => { }); observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; other.Dispose(); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; connection.OnDataReceived.RemoveObserver(\"other\"); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; connection.OnDataReceived.{|CS7036:RemoveObserver|}(); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; connection.OnDataReceived.RemoveObserver(connection.OnDataReceived.EventName); Transport transport = new(connection);")]
    [InlineData("string text = {|#0:connection.OnDataReceived.AddObserver(e => { })|}.ToString()!; Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; Action later = () => observer.Dispose(); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; Transport transport = new(connection); observer.Dispose();")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; observer.ToString(); Transport transport = new(connection);")]
    [InlineData("if (flag) { {|#0:connection.OnDataReceived.AddObserver(e => { })|}; } Transport transport = new(connection);")]
    [InlineData("if (flag) { return; } {|#0:connection.OnDataReceived.AddObserver(e => { })|}; Transport transport = new(connection);")]
    [InlineData("if (flag) { {|#0:connection.OnDataReceived.AddObserver(e => { })|}; Action later = () => { return; }; } Transport transport = new(connection);")]
    [InlineData("try { Run(); } catch (Exception) { {|#0:connection.OnDataReceived.AddObserver(e => { })|}; } finally { Transport transport = new(connection); }")]
    [InlineData("try { {|#0:connection.OnDataReceived.AddObserver(e => { })|}; } catch (Exception) { Transport transport = new(connection); }")]
    [InlineData("using EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; Transport transport = new(connection);")]
    [InlineData("for (EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; flag;) { } Transport transport = new(connection);")]
    [InlineData("using (new System.IO.MemoryStream()) { {|#0:connection.OnDataReceived.AddObserver(e => { })|}; } Transport transport = new(connection);")]
    [InlineData("object chosen = {|#0:connection.OnDataReceived.AddObserver(e => { })|} is null ? new Transport(connection) : null;")]
    [InlineData("object chosen = new Transport(connection) is null ? {|#0:connection.OnDataReceived.AddObserver(e => { })|} : null;")]
    [InlineData("switch ({|#0:connection.OnDataReceived.AddObserver(e => { })|}) { default: Transport transport = new(connection); break; }")]
    [InlineData("switch (new Transport(connection)) { default: {|#0:connection.OnDataReceived.AddObserver(e => { })|}; break; }")]
    [InlineData("object chosen = {|#0:connection.OnDataReceived.AddObserver(e => { })|} switch { _ => new Transport(connection) };")]
    [InlineData("object chosen = new Transport(connection) switch { _ => {|#0:connection.OnDataReceived.AddObserver(e => { })|} };")]
    [InlineData("try { Transport transport = new(connection); } catch (Exception) { {|#0:connection.OnDataReceived.AddObserver(e => { })|}; }")]
    [InlineData("{|#0:connection.OnDataReceived.AddObserver(e => { Transport transport = new(connection); })|};")]
    [InlineData("if (new Transport(connection) is null) { {|#0:connection.OnDataReceived.AddObserver(e => { })|}; }")]
    [InlineData("if ({|#0:connection.OnDataReceived.AddObserver(e => { })|} is null) { Transport transport = new(connection); }")]
    public async Task ObserverTheTransportCanMeet_ReportsWarning(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver032_ConnectionDataReceivedObserverAnalyzer>(
            CreateCoexistenceTestCode(statements),
            new DiagnosticResult(BiDiDriver032_ConnectionDataReceivedObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("AddObserver", "connection"));
    }

    private static string CreateCoexistenceTestCode(string statements)
    {
        return $$"""
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(WebSocketConnection connection, bool flag)
                    {
                        {{statements}}
                    }

                    private static void Run()
                    {
                    }
                }
            }
            """;
    }

    [Fact]
    public async Task ObserverReleasedBeforeTransportInTopLevelProgram_ReportsOnlyHeldObserver()
    {
        // A top-level statement's scope is the whole program, so a using declaration there holds the observer to the end.
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            WebSocketConnection released = new WebSocketConnection();
            EventObserver<ConnectionDataReceivedEventArgs> observer = released.OnDataReceived.AddObserver(e => { });
            observer.Dispose();
            Transport first = new(released);

            WebSocketConnection held = new WebSocketConnection();
            using EventObserver<ConnectionDataReceivedEventArgs> heldObserver = {|#0:held.OnDataReceived.AddObserver(e => { })|};
            Transport second = new(held);
            """;

        RealAssemblyAnalyzerTest<BiDiDriver032_ConnectionDataReceivedObserverAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver032_ConnectionDataReceivedObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("AddObserver", "held"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer added inside the construction of the transport, as a constructor argument or in its
    /// initializer, is reported rather than making the analyzer throw.
    /// </summary>
    /// <param name="construction">The construction, with the reported call marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("new TaggedTransport(connection, {|#0:connection.OnDataReceived.AddObserver(e => { })|})")]
    [InlineData("new TaggedTransport(connection, null) { Tag = {|#0:connection.OnDataReceived.AddObserver(e => { })|} }")]
    public async Task ObserverAddedInsideTheTransportConstruction_ReportsWarning(string construction)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TaggedTransport : Transport
                {
                    public TaggedTransport(Connection connection, object? tag)
                        : base(connection)
                    {
                        this.Tag = tag;
                    }

                    public object? Tag { get; set; }
                }

                public class TestClass
                {
                    public void TestMethod(WebSocketConnection connection)
                    {
                        Transport transport = {{construction}};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver032_ConnectionDataReceivedObserverAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver032_ConnectionDataReceivedObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("AddObserver", "connection"));
    }

    /// <summary>
    /// Tests that reassigning a connection does not hide a mistake made with another variable of the same name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WhenVariableOfSameNameIsReassigned_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver other, string url)
                    {
                        {
                            WebSocketConnection connection = new();
                            connection = new WebSocketConnection();
                        }

                        {
                            WebSocketConnection connection = new();
                            {|#0:connection.OnDataReceived.AddObserver(args => { })|};
                            Transport transport = new(connection);
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver032_ConnectionDataReceivedObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("AddObserver", "connection");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver032_ConnectionDataReceivedObserverAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests an observer that is held, or a transport that is disposed, in another form than a plain local.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = (connection.OnDataReceived.AddObserver(e => { })); observer.Dispose(); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { })!; observer?.Dispose(); Transport transport = new(connection);")]
    [InlineData("IDisposable observer = (IDisposable)connection.OnDataReceived.AddObserver(e => { }); observer.Dispose(); Transport transport = new(connection);")]
    [InlineData("{ using IDisposable observer = (IDisposable)connection.OnDataReceived.AddObserver(e => { }); } Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer; (observer) = connection.OnDataReceived.AddObserver(e => { }); observer.Dispose(); Transport transport = new(connection);")]
    [InlineData("(this.kept) = connection.OnDataReceived.AddObserver(e => { }); this.kept.Dispose(); Transport transport = new(connection);")]
    [InlineData("Action clean; EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); (clean) = () => observer.Dispose(); clean(); Transport transport = new(connection);")]
    [InlineData("Action clean; EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; (clean) = () => observer.Dispose(); (clean) = () => { }; Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs>[] all = new EventObserver<ConnectionDataReceivedEventArgs>[1]; all[0] = connection.OnDataReceived.AddObserver(e => { }); Transport transport = new(connection);")]
    [InlineData("kept = connection.OnDataReceived.AddObserver(e => { }); kept.Dispose(); Transport transport = new(connection);")]
    [InlineData("this.kept = connection.OnDataReceived.AddObserver(e => { }); this.kept.Dispose(); Transport transport = new(connection);")]
    [InlineData("this.kept = connection.OnDataReceived.AddObserver(e => { }); this.kept?.Dispose(); Transport transport = new(connection);")]
    [InlineData("(EventObserver<ConnectionDataReceivedEventArgs> observer, int other) = (connection.OnDataReceived.AddObserver(e => { }), 1); observer.Dispose(); Transport transport = new(connection);")]
    [InlineData("(EventObserver<ConnectionDataReceivedEventArgs>, int) pair = (connection.OnDataReceived.AddObserver(e => { }), 1); pair.Item1.Dispose(); Transport transport = new(connection);")]
    [InlineData("System.Collections.Generic.List<IDisposable> observers = [connection.OnDataReceived.AddObserver(e => { })]; observers[0].Dispose(); Transport transport = new(connection);")]
    [InlineData("if (connection.OnDataReceived.AddObserver(e => { }) is { } observer) { observer.Dispose(); } Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); Release(observer); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); observer.DisposeWith(1); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); void Clean() { observer.Dispose(); } Clean(); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); Action clean = observer.Dispose; clean(); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); Action clean = () => observer.Dispose(); clean(); Transport transport = new(connection);")]
    [InlineData("Action clean; EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); clean = () => observer.Dispose(); clean(); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); Invoke(() => observer.Dispose()); Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = connection.OnDataReceived.AddObserver(e => { }); connection.OnDataReceived.RemoveObserver(observer?.Id!); Transport transport = new(connection);")]
    [InlineData("Transport transport = new(connection); await transport.DisposeAsync(); connection.OnDataReceived.AddObserver(e => { });")]
    [InlineData("Transport transport; transport = (new Transport(connection)); await transport.DisposeAsync(); connection.OnDataReceived.AddObserver(e => { });")]
    [InlineData("await using (Transport transport = new(connection)) { } connection.OnDataReceived.AddObserver(e => { });")]
    [InlineData("{ await using Transport transport = new(connection); } connection.OnDataReceived.AddObserver(e => { });")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = ({|#0:connection.OnDataReceived.AddObserver(e => { })|}); Transport transport = new(connection);")]
    [InlineData("this.kept = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; Transport transport = new(connection); this.kept.Dispose();")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; int length = observer.Id.Length; Transport transport = new(connection);")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; void Clean() { observer.Dispose(); } Transport transport = new(connection); Clean();")]
    [InlineData("Action clean; EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; clean = () => observer.Dispose(); Transport transport = new(connection);")]
    [InlineData("Transport transport = new(connection); {|#0:connection.OnDataReceived.AddObserver(e => { })|}; await transport.DisposeAsync();")]
    [InlineData("await using Transport transport = new(connection); {|#0:connection.OnDataReceived.AddObserver(e => { })|};")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; Action<IDisposable> release = static observer => observer.Dispose(); Transport transport = new(connection);")]
    [InlineData("Invoke(() => { EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; Transport transport = new(connection); }); void Other(IDisposable observer) { observer.Dispose(); }")]
    [InlineData("Transport transport = new(connection); Interlocked.Exchange(ref connection, new WebSocketConnection()); connection.OnDataReceived.AddObserver(e => { });")]
    [InlineData("Transport transport = new(connection); transport.ToString(); {|#0:connection.OnDataReceived.AddObserver(e => { })|};")]
    [InlineData("object made = new object[] { new Transport(connection) }; {|#0:connection.OnDataReceived.AddObserver(e => { })|};")]
    [InlineData("EventObserver<ConnectionDataReceivedEventArgs> observer = {|#0:connection.OnDataReceived.AddObserver(e => { })|}; _ = observer?{|CS0021:[0]|}; Transport transport = new(connection);")]
    public async Task ObserverAndTransport_ReportedOnlyWhereBothMayHoldTheEvent(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private EventObserver<ConnectionDataReceivedEventArgs>? kept;

                    public async Task TestMethod(Connection connection)
                    {
                        {{statements}}
                        await Task.Yield();
                    }

                    private static void Release(IDisposable value) => value.Dispose();

                    private static void Invoke(Action action) => action();
                }

                public static class ObserverExtensions
                {
                    public static void DisposeWith(this IDisposable value, int count) => value.Dispose();
                }
            }
            """;

        DiagnosticResult[] expected = statements.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver032_ConnectionDataReceivedObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("AddObserver", "connection")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver032_ConnectionDataReceivedObserverAnalyzer>(testCode, expected);
    }
}
