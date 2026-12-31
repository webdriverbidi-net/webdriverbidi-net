// <copyright file="BiDiDriver026AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver026 analyzer, which flags an explicit ExecuteCommandAsync&lt;T&gt; type
/// argument that disagrees with the command's result type.
/// </summary>
public class BiDiDriver026AnalyzerTests
{
    [Fact]
    public async Task MismatchedTypeArgument_ReportsError()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public record WrongResult : CommandResult
                {
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.ExecuteCommandAsync<{|#0:WrongResult|}>(new StatusCommandParameters());
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WrongResult", "StatusCommandResult");

        RealAssemblyAnalyzerTest<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task MatchingTypeArgument_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.ExecuteCommandAsync<StatusCommandResult>(new StatusCommandParameters());
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer>(testCode);
    }

    [Fact]
    public async Task BaseTypeArgument_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        // CommandResult is a base of StatusCommandResult, so 'result is CommandResult'
                        // succeeds at runtime; the call is safe.
                        await driver.ExecuteCommandAsync<CommandResult>(new StatusCommandParameters());
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer>(testCode);
    }

    [Fact]
    public async Task NoExplicitTypeArgument_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.ExecuteCommandAsync(new StatusCommandParameters());
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer>(testCode);
    }

    [Fact]
    public async Task NonExecuteCommandInvocations_NoDiagnostic()
    {
        string testCode = """
            using System;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        NoOp();                       // invocation that is not a member access
                        var empty = Array.Empty<int>();  // generic member call, different name
                    }

                    private void NoOp()
                    {
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer>(testCode);
    }

    [Fact]
    public async Task UnresolvedExecuteCommandAsync_NoDiagnostic()
    {
        // A method named ExecuteCommandAsync that does not exist yields a null symbol; the analyzer
        // must not report or crash. Cannot be reproduced against the real API.
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class Foo
                {
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        var foo = new Foo();
                        var task = foo.{|CS1061:ExecuteCommandAsync<StatusCommandResult>|}(new StatusCommandParameters());
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExecuteCommandAsyncOnNonExecutorType_NoDiagnostic()
    {
        // A same-named ExecuteCommandAsync on a type that is not the driver is not the
        // library's method, so a mismatched type argument is not reported.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class FakeExecutor
                {
                    public Task<T> ExecuteCommandAsync<T>(CommandParameters commandParameters) => null!;
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        var fake = new FakeExecutor();
                        var task = fake.ExecuteCommandAsync<StatusCommandResult>(new StatusCommandParameters());
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task NonGenericCommandParametersArgument_NoDiagnostic()
    {
        // A CommandParameters that is not CommandParameters<T> has no statically known result type, so
        // the analyzer cannot compare and does not report.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class PlainParameters : CommandParameters
                {
                    public override string MethodName => "plain";

                    public override Type ResponseType => typeof(object);
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.ExecuteCommandAsync<StatusCommandResult>(new PlainParameters());
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task OpenTypeParameterAsTypeArgument_NoDiagnostic()
    {
        // The requested type is an open type parameter, so the outcome is not statically determinable.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task Wrap<TResult>(BiDiDriver driver)
                        where TResult : CommandResult
                    {
                        await driver.ExecuteCommandAsync<TResult>(new StatusCommandParameters());
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer>(testCode);
    }

    [Fact]
    public async Task OpenTypeParameterAsCommandResult_NoDiagnostic()
    {
        // The command's result type is an open type parameter, so the outcome is not statically
        // determinable.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task Wrap<TResult>(BiDiDriver driver, CommandParameters<TResult> parameters)
                        where TResult : CommandResult
                    {
                        await driver.ExecuteCommandAsync<StatusCommandResult>(parameters);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer>(testCode);
    }

    [Fact]
    public async Task MismatchedTypeArgumentWithNamedAndReorderedArguments_ReportsError()
    {
        // The parameters argument is found by its type, not its position, so a named argument written after
        // another one is still checked.
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public record WrongResult : CommandResult
                {
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken cancellationToken)
                    {
                        await driver.ExecuteCommandAsync<{|#0:WrongResult|}>(cancellationToken: cancellationToken, commandParameters: new StatusCommandParameters());
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WrongResult", "StatusCommandResult");

        RealAssemblyAnalyzerTest<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task MatchingTypeArgumentWithNamedArguments_NoDiagnostic()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken cancellationToken)
                    {
                        await driver.ExecuteCommandAsync<StatusCommandResult>(cancellationToken: cancellationToken, commandParameters: new StatusCommandParameters());
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExecuteCommandAsync_OnImplicitThisOrConditionalReceiver_ReportsError()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public record WrongResult : CommandResult
                {
                }

                public class CustomDriver : BiDiDriver
                {
                    public async Task CheckAsync()
                    {
                        await ExecuteCommandAsync<{|#0:WrongResult|}>(new StatusCommandParameters());
                    }
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver? driver)
                    {
                        await (driver?.ExecuteCommandAsync<{|#1:WrongResult|}>(new StatusCommandParameters()) ?? Task.FromResult<WrongResult>(null!));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("WrongResult", "StatusCommandResult"),
            new DiagnosticResult(BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1).WithArguments("WrongResult", "StatusCommandResult"));
    }

    /// <summary>
    /// Tests that a type argument derived from the command's result type is not reported: the call succeeds whenever
    /// the response is of that type.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DerivedTypeArgument_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task<RemoteValue> TestMethod(BiDiDriver driver, EvaluateCommandParameters parameters)
                    {
                        EvaluateResultSuccess success = await driver.ExecuteCommandAsync<EvaluateResultSuccess>(parameters);
                        return success.Result;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a derived driver's own overload is not taken for the library method whose name it shares.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OwnExecuteCommandAsyncOverload_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class CustomDriver : BiDiDriver
                {
                    public Task StopAsync(int attempts) => Task.CompletedTask;

                    public Task DisposeAsync(bool flush) => Task.CompletedTask;

                    public void RegisterEvent<T>(string eventName) { }

                    public Task<T> ExecuteCommandAsync<T>(CommandParameters<StatusCommandResult> parameters, int attempts) => Task.FromResult(default(T)!);
                }

                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        CustomDriver driver = new();
                        await driver.ExecuteCommandAsync<string>(new StatusCommandParameters(), 1);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a result type that names a type parameter is not judged, since the caller may make the two the same.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ResultTypeNamingATypeParameter_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public record Envelope<T> : CommandResult;

            public class EnvelopeCommandParameters<T> : CommandParameters<Envelope<T>>
            {
                public override string MethodName => "custom.envelope";
            }

            public class TestClass
            {
                public Task ExecuteAsync<TItem>(BiDiDriver driver) => driver.ExecuteCommandAsync<Envelope<TItem>>(new EnvelopeCommandParameters<int>());

                public Task ExecuteOpenAsync<TItem>(BiDiDriver driver) => driver.ExecuteCommandAsync<Envelope<int>>(new EnvelopeCommandParameters<TItem>());
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a consumer's own module host, which may answer with any result, is not judged, and that a derived
    /// driver's override of the library's method is.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OwnModuleHost_NoDiagnosticButOverrideReportsError()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public record CustomResult : CommandResult;

            public abstract class CannedHost : IBiDiModuleHost
            {
                public abstract Task<T> ExecuteCommandAsync<T>(CommandParameters parameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
                    where T : CommandResult;
            }

            public class CustomDriver : BiDiDriver
            {
                public override Task<T> ExecuteCommandAsync<T>(CommandParameters parameters, TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default)
                    => base.ExecuteCommandAsync<T>(parameters, timeoutOverride, cancellationToken);
            }

            public class TestClass
            {
                public async Task TestMethod(CannedHost host, CustomDriver driver)
                {
                    await host.ExecuteCommandAsync<CustomResult>(new StatusCommandParameters());
                    await driver.ExecuteCommandAsync<{|#0:CustomResult|}>(new StatusCommandParameters());
                }
            }
            """;

        // The members the interface asks for and this host leaves out change nothing the rule reads.
        RealAssemblyAnalyzerTest<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer> test = new()
        {
            TestCode = testCode,
            CompilerDiagnostics = CompilerDiagnostics.None,
        };
        test.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("CustomResult", "StatusCommandResult"));

        await test.RunAsync(TestContext.Current.CancellationToken);
    }
}
