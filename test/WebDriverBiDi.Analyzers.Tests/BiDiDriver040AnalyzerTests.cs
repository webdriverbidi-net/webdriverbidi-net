// <copyright file="BiDiDriver040AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver040 analyzer.
/// </summary>
/// <remarks>
/// The control-flow walk these tests exercise is the one BIDI029, BIDI038 and BIDI039 use, so the cases here
/// cover what this rule adds to it: which members of each type throw after disposal, that only the library's
/// own declarations are judged, and that only a call on the variable itself is.
/// </remarks>
public class BiDiDriver040AnalyzerTests
{
    [Fact]
    public async Task TransportGuardedMembersAfterDisposeAsync_ReportError()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Connection connection, string url, IJsonTypeInfoResolver resolver)
                    {
                        Transport transport = new Transport(connection);
                        await transport.DisposeAsync();
                        await {|#0:transport.ConnectAsync(url)|};
                        await {|#1:transport.SendCommandAsync(new StatusCommandParameters())|};
                        await {|#2:transport.RegisterTypeInfoResolverAsync(resolver)|};
                    }
                }
            }
            """;

        await VerifyAsync(testCode, Expect("ConnectAsync", "transport", "Transport"), Expect("SendCommandAsync", "transport", "Transport", 1), Expect("RegisterTypeInfoResolverAsync", "transport", "Transport", 2));
    }

    [Fact]
    public async Task ConnectionGuardedMembersAfterDisposeAsync_ReportError()
    {
        // Both members are declared on Connection, which the message names, whatever the local's own type.
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        WebSocketConnection connection = new WebSocketConnection();
                        await connection.DisposeAsync();
                        await {|#0:connection.StartAsync(url)|};
                        await {|#1:connection.SendDataAsync(new byte[1])|};
                    }
                }
            }
            """;

        await VerifyAsync(testCode, Expect("StartAsync", "connection", "Connection"), Expect("SendDataAsync", "connection", "Connection", 1));
    }

    [Fact]
    public async Task UnguardedMembersAfterDisposal_NoDiagnostic()
    {
        // None of these throws on a disposed instance.
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Connection connection, Command command)
                    {
                        Transport transport = new Transport(connection);
                        WebSocketConnection socket = new WebSocketConnection();
                        await transport.DisposeAsync();
                        await socket.DisposeAsync();
                        await transport.DisconnectAsync();
                        transport.CancelCommand(command);
                        transport.RegisterEventMessage<string>("custom.event");
                        await socket.StopAsync();
                        await transport.DisposeAsync();
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task UseAfterAwaitUsingStatement_ReportsError()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Connection connection, string url)
                    {
                        Transport transport = new Transport(connection);
                        await using (transport)
                        {
                        }

                        await {|#0:transport.ConnectAsync(url)|};
                    }
                }
            }
            """;

        await VerifyAsync(testCode, Expect("ConnectAsync", "transport", "Transport"));
    }

    [Fact]
    public async Task UseAfterConditionalDisposal_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Connection connection, string url, bool flag)
                    {
                        Transport transport = new Transport(connection);
                        if (flag)
                        {
                            await transport.DisposeAsync();
                        }

                        await transport.ConnectAsync(url);
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task DerivedTransportWithoutOverride_ReportsError()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public class CustomTransport : Transport
                    {
                        public CustomTransport(Connection connection)
                            : base(connection)
                        {
                        }
                    }

                    public async Task TestMethod(Connection connection, string url)
                    {
                        CustomTransport transport = new CustomTransport(connection);
                        await transport.DisposeAsync();
                        await {|#0:transport.ConnectAsync(url)|};
                    }
                }
            }
            """;

        await VerifyAsync(testCode, Expect("ConnectAsync", "transport", "Transport"));
    }

    [Fact]
    public async Task DerivedTransportOverride_NoDiagnostic()
    {
        // An override need not call the base member, so whether it throws is unknown.
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public class CustomTransport : Transport
                    {
                        public CustomTransport(Connection connection)
                            : base(connection)
                        {
                        }

                        public override Task ConnectAsync(string connectionString, System.Threading.CancellationToken cancellationToken = default) => Task.CompletedTask;
                    }

                    public async Task TestMethod(Connection connection, string url)
                    {
                        CustomTransport transport = new CustomTransport(connection);
                        await transport.DisposeAsync();
                        await transport.ConnectAsync(url);
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task TransportHandedToDriverBeforeDisposal_ReportsError()
    {
        // Disposal cannot be undone by the code the transport was handed to, so handing it on does not stop the tracking.
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Connection connection, string url)
                    {
                        Transport transport = new Transport(connection);
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(10), transport);
                        await transport.DisposeAsync();
                        await {|#0:transport.ConnectAsync(url)|};
                    }
                }
            }
            """;

        await VerifyAsync(testCode, Expect("ConnectAsync", "transport", "Transport"));
    }

    [Fact]
    public async Task CallsNotMadeOnTheVariable_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    private static Transport CreateTransport(Connection connection) => new Transport(connection);

                    public async Task TestMethod(Connection connection, string url)
                    {
                        Transport transport = new Transport(connection);
                        await transport.DisposeAsync();
                        await CreateTransport(connection).ConnectAsync(url);
                        transport.OnLogMessage.AddObserver(args => { });
                        string trimmed = url.Trim();
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task UseOfTransportConstructedAsOverridingType_ReportsNothing()
    {
        // The derived type's override need not reach the library's guard, however the local is declared.
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Connection connection, string url)
                    {
                        Transport transport = new LoopbackTransport(connection);
                        await transport.DisposeAsync();
                        await transport.ConnectAsync(url);
                    }
                }

                public class LoopbackTransport : Transport
                {
                    public LoopbackTransport(Connection connection)
                        : base(connection)
                    {
                    }

                    public override Task ConnectAsync(string connectionString, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    private static DiagnosticResult Expect(string methodName, string variableName, string typeName, int location = 0)
    {
        return new DiagnosticResult(BiDiDriver040_TransportOrConnectionUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(location)
            .WithArguments(methodName, variableName, typeName);
    }

    private static async Task VerifyAsync(string testCode, params DiagnosticResult[] expected)
    {
        RealAssemblyAnalyzerTest<BiDiDriver040_TransportOrConnectionUseAfterDisposalAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.AddRange(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TransportUseAfterDoLoopLeftByContinueBeforeDispose_ReportsNothing()
    {
        // A continue ends the iteration with the state it is reached with, so the disposal after it has not certainly run.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Connection connection, string url, bool keep)
                    {
                        Transport transport = new Transport(connection);
                        do
                        {
                            if (keep)
                            {
                                continue;
                            }

                            await transport.DisposeAsync();
                        }
                        while (false);

                        await transport.ConnectAsync(url);
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }
}
