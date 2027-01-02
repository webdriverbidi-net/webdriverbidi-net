// <copyright file="BiDiDriver043AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver043 analyzer.
/// </summary>
public class BiDiDriver043AnalyzerTests
{
    [Fact]
    public async Task DisposeAsync_WithoutStopAsync_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        IBiDiDriverLifecycleManager driver = new BiDiDriver();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(13, 19, 13, 40)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task DisposeAsync_WithStopAsync_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.StopAsync();
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeAsync_WithStopAsyncInSameSwitchSection_NoDiagnostic()
    {
        // The statements of a switch section are a statement list of their own. A stop written next
        // to the disposal there must count, just as it does inside a block.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int mode)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");

                        switch (mode)
                        {
                            case 1:
                                await driver.StopAsync();
                                await driver.DisposeAsync();
                                break;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeAsync_WithStopAsyncInTryFinally_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        finally
                        {
                            await driver.StopAsync();
                            await driver.DisposeAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeAsync_InFinallyWithStopAsyncInTryBlock_NoDiagnostic()
    {
        // A DisposeAsync in a finally clause runs after the associated try block, so a
        // StopAsync inside that try block precedes it even though the two calls share no
        // containing block.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        try
                        {
                            await driver.StopAsync();
                        }
                        finally
                        {
                            await driver.DisposeAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeAsync_InFinallyWithStopAsyncOnlyInCatchBlock_ReportsWarning()
    {
        // A StopAsync that appears only in a catch block runs only on the exceptional path;
        // on the normal path the driver is disposed without being stopped, so the
        // diagnostic still applies.
        string testCode = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        catch (Exception)
                        {
                            await driver.StopAsync();
                        }
                        finally
                        {
                            await {|#0:driver.DisposeAsync()|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyAnalyzerTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DisposeAsync_InsideLambdaInsideFinally_ReportsWarning()
    {
        // A DisposeAsync inside a nested function runs when the delegate is invoked, not at
        // its textual position, so the enclosing try block's ordering guarantees do not apply
        // to it; the ancestor walk stops at the nested-function boundary and the diagnostic
        // stands.
        string testCode = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StopAsync();
                        }
                        finally
                        {
                            Func<Task> disposeLater = async () => await {|#0:driver.DisposeAsync()|};
                            await disposeLater();
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyAnalyzerTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DisposeAsync_WithStopAsyncAfter_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.DisposeAsync();
                        await driver.StopAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(13, 19, 13, 40)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task MultipleDrivers_DisposeAsyncWithoutStopAsync_ReportsMultipleInfo()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver1 = new();
                        BiDiDriver driver2 = new();
                        await driver1.StartAsync("ws://localhost:9222");
                        await driver2.StartAsync("ws://localhost:9223");
                        await driver1.DisposeAsync();
                        await driver2.DisposeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected1 = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(15, 19, 15, 41)
            .WithArguments("driver1");

        DiagnosticResult expected2 = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(16, 19, 16, 41)
            .WithArguments("driver2");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected1, expected2);
    }

    [Fact]
    public async Task MultipleDrivers_OneWithStopAsync_ReportsWarningForOtherDriver()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver1 = new();
                        BiDiDriver driver2 = new();
                        await driver1.StartAsync("ws://localhost:9222");
                        await driver2.StartAsync("ws://localhost:9223");
                        await driver1.StopAsync();
                        await driver1.DisposeAsync();
                        await driver2.DisposeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(17, 19, 17, 41)
            .WithArguments("driver2");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task NonBiDiDriverDisposeAsync_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class CustomDisposable : IAsyncDisposable
                {
                    public ValueTask DisposeAsync()
                    {
                        return ValueTask.CompletedTask;
                    }
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        CustomDisposable custom = new();
                        await custom.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task MethodWithoutBody_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public interface ITestInterface
                {
                    Task TestMethod();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeAsync_InConditional_WithoutStopAsync_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool shouldDispose)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");

                        if (shouldDispose)
                        {
                            await driver.DisposeAsync();
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(16, 23, 16, 44)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task DisposeAsync_WithStopAsyncInSameConditional_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool shouldDispose)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");

                        if (shouldDispose)
                        {
                            await driver.StopAsync();
                            await driver.DisposeAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeAsync_StopAsyncOnDifferentDriver_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver1 = new();
                        BiDiDriver driver2 = new();
                        await driver1.StartAsync("ws://localhost:9222");
                        await driver2.StartAsync("ws://localhost:9223");
                        await driver2.StopAsync();
                        await driver1.DisposeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(16, 19, 16, 41)
            .WithArguments("driver1");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that DisposeAsync called through a method invocation chain (not a simple
    /// identifier) does not report a diagnostic — exercises GetDriverVariableName returning
    /// null (line 122) because the expression is not a MemberAccessExpressionSyntax with an
    /// identifier base.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_OnMethodCallResult_DoesNotReportDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await GetDriver().DisposeAsync();
                    }

                    private static BiDiDriver GetDriver() => new BiDiDriver();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that DisposeAsync inside a deeply nested block (where GetContainingBlock
    /// would return null if the driver call is at the compilation-unit level) does not
    /// crash — exercises the null return from GetContainingBlock (line 158) by placing
    /// DisposeAsync in an expression-bodied member with no enclosing block.
    /// Also exercises GetStatements returning empty (line 227) for the expression-bodied path.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_InExpressionBodiedMethod_ReportsWarning()
    {
        // Expression-bodied method: HasStopAsyncBefore will find no containing BlockSyntax
        // or MethodDeclarationSyntax with a body → exercises GetStatements returning empty.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    // Expression-bodied async method — method.Body is null
                    public Task TestMethod(BiDiDriver driver) => Dispose(new WebDriverBiDi.Protocol.Transport() { ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect },
                        driver.DisposeAsync().AsTask());

                    private static Task Dispose(object transport, Task disposal) => disposal;
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(10, 13, 10, 34)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that DisposeAsync nested inside an if-block is handled — exercises
    /// GetContainingBlock walking more than one parent level (line 145 while loop body)
    /// and HasStopAsyncBeforeInStatements iterating statements (line 182 foreach body).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_InsideIfBlock_WithStopAsync_DoesNotReport()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.StopAsync();
                        if (true)
                        {
                            await driver.DisposeAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that when a Collect behavior is assigned on the driver in the same method and
    /// DisposeAsync is called without StopAsync, BIDI043 is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_WithCollectBehaviorOnDriver_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        driver.TransportConfiguration.EventHandlerExceptionBehavior = TransportErrorBehavior.Collect;
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(14, 19, 14, 40)
            .WithMessage("Call StopAsync on 'driver' before calling DisposeAsync; a TransportErrorBehavior is set to Collect, and DisposeAsync discards collected errors without throwing them");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a Collect behavior set through a Transport object initializer (the form used in
    /// the documentation samples) is detected — exercises the identifier-name branch of the
    /// assignment-target check.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_WithCollectBehaviorInTransportInitializer_ReportsWarning()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        Transport transport = new Transport(new WebSocketConnection())
                        {
                            ProtocolErrorBehavior = TransportErrorBehavior.Collect,
                        };
                        BiDiDriver driver = new(TimeSpan.FromSeconds(30), transport);
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(18, 19, 18, 40)
            .WithMessage("Call StopAsync on 'driver' before calling DisposeAsync; a TransportErrorBehavior is set to Collect, and DisposeAsync discards collected errors without throwing them");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a Collect behavior assignment does not produce a diagnostic when StopAsync
    /// precedes DisposeAsync.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_WithCollectBehaviorAndStopAsync_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        driver.TransportConfiguration.UnknownMessageBehavior = TransportErrorBehavior.Collect;
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.StopAsync();
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that assigning a behavior other than Collect (Terminate) reports nothing — exercises the field-name check failing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_WithTerminateBehavior_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        driver.TransportConfiguration.UnexpectedErrorBehavior = TransportErrorBehavior.Terminate;
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a field named Collect on an unrelated enum, assigned to a same-named property on
    /// an unrelated type, reports nothing — exercises the containing-type check failing — and that
    /// assignments whose target is neither a member access nor an identifier (element access) and
    /// assignments to unrelated properties are skipped.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_WithUnrelatedCollectFieldAndOtherAssignments_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public enum OtherBehavior
                {
                    Collect,
                }

                public class OtherSettings
                {
                    public OtherBehavior ProtocolErrorBehavior { get; set; }

                    public string Name { get; set; } = "";
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        int[] values = new int[1];
                        values[0] = 1;
                        OtherSettings settings = new OtherSettings();
                        settings.Name = "unrelated";
                        settings.ProtocolErrorBehavior = OtherBehavior.Collect;
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that two DisposeAsync calls without StopAsync in a Collect-configured method both
    /// report BIDI043, and that the Collect lookup is performed once and reused for the second call.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MultipleDrivers_WithCollectBehavior_ReportsWarningForEach()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver first = new();
                        first.TransportConfiguration.ProtocolErrorBehavior = TransportErrorBehavior.Collect;
                        BiDiDriver second = new();
                        await first.DisposeAsync();
                        await second.DisposeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expectedFirst = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(14, 19, 14, 39)
            .WithMessage("Call StopAsync on 'first' before calling DisposeAsync; a TransportErrorBehavior is set to Collect, and DisposeAsync discards collected errors without throwing them");

        DiagnosticResult expectedSecond = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(15, 19, 15, 40)
            .WithMessage("Call StopAsync on 'second' before calling DisposeAsync; a TransportErrorBehavior is set to Collect, and DisposeAsync discards collected errors without throwing them");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expectedFirst, expectedSecond);
    }

    [Fact]
    public async Task AwaitUsingDeclaration_WithoutStopAsync_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using BiDiDriver {|#0:driver|} = new();
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task AwaitUsingDeclaration_WithStopAsyncLaterInBlock_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        if (driver.IsStarted)
                        {
                            await driver.StopAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task AwaitUsingDeclaration_WithCollectBehavior_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        await using BiDiDriver {|#0:driver|} = new();
                        driver.TransportConfiguration.ProtocolErrorBehavior = TransportErrorBehavior.Collect;
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task AwaitUsingDeclaration_OfNonDriverType_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using System.IO.MemoryStream stream = new();
                        await stream.FlushAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task AwaitUsingDeclaration_DirectlyInSwitchSection_IsSkippedWithoutCrashing()
    {
        // A using declaration directly inside a switch section is a compile error (CS8647), so the
        // declaration has no enclosing block and therefore no well-defined disposal scope. The
        // analyzer must skip it rather than crash; only the compiler error is reported.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int mode)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        switch (mode)
                        {
                            case 1:
                                await using BiDiDriver driver = new();
                                break;
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(DiagnosticResult.CompilerError("CS8647").WithSpan(14, 21, 14, 59));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UsingStatement_WithoutAwait_NoDiagnostic()
    {
        // A synchronous `using` statement does not call DisposeAsync, so it is not this analyzer's concern.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        using (System.IO.MemoryStream stream = new())
                        {
                            await stream.FlushAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithDeclaration_WithoutStopAsync_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using (BiDiDriver {|#0:driver|} = new())
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithDeclaration_WithStopAsync_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using (BiDiDriver driver = new())
                        {
                            await driver.StartAsync("ws://localhost:9222");
                            await driver.StopAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithDeclarationOfNonDriverType_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using (System.IO.MemoryStream stream = new())
                        {
                            await stream.FlushAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithExpression_WithoutStopAsync_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await using ({|#0:driver|})
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithNonDriverExpression_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        System.IO.MemoryStream stream = new();
                        await using (stream)
                        {
                            await stream.FlushAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithMethodCallExpression_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using (CreateDriver())
                        {
                        }
                    }

                    private static BiDiDriver CreateDriver() => new();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeAsync_InTopLevelProgram_ReportsWarning()
    {
        // The analysis must run over a top-level program's global statements: GetContainingBlock walks
        // up to the compilation unit, and the body statements come from the global statements.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
            BiDiDriver driver = new();
            await driver.StartAsync("ws://localhost:9222");
            await {|#0:driver.DisposeAsync()|};
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyAnalyzerTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DisposeAsync_InExpressionBodiedConstructor_ReportsWarning()
    {
        // An expression-bodied constructor: GetContainingBlock walks up to the constructor, and the
        // executable body is the arrow expression.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public TestClass(BiDiDriver driver) => Dispose(new WebDriverBiDi.Protocol.Transport() { ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect },
                        driver.DisposeAsync().AsTask());

                    private static Task Dispose(object transport, Task disposal) => disposal;
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithSpan(9, 13, 9, 34)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a driver held in a field and disposed through <c>this.</c> (the spelling StyleCop's SA1101 enforces) is reported like a local.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_OnThisField_WithoutStopAsync_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new();

                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await this.driver.StartAsync("ws://localhost:9222");
                        await {|#0:this.driver.DisposeAsync()|};
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// Tests that a <c>this.driver.StopAsync()</c> before <c>this.driver.DisposeAsync()</c> is correlated by the field's name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_OnThisField_WithStopAsyncOnThisField_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new();

                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await this.driver.StartAsync("ws://localhost:9222");
                        await this.driver.StopAsync();
                        await this.driver.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that an <c>await using var</c> declaration in a top-level program, whose parent is a global statement rather than a block, is reported when no later global statement stops the driver.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingDeclaration_InTopLevelProgram_WithoutStopAsync_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
            await using BiDiDriver {|#0:driver|} = new();
            await driver.StartAsync("ws://localhost:9222");
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyAnalyzerTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an <c>await using var</c> declaration in a top-level program is not reported when a later global statement stops the driver.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingDeclaration_InTopLevelProgram_WithStopAsync_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
            await using BiDiDriver driver = new();
            await driver.StartAsync("ws://localhost:9222");
            await driver.StopAsync();
            """;

        RealAssemblyAnalyzerTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that <c>await using (this.driver)</c> is reported on the receiver expression when the body does not stop the driver.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingStatement_WithThisFieldExpression_WithoutStopAsync_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new();

                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using ({|#0:this.driver|})
                        {
                            await this.driver.StartAsync("ws://localhost:9222");
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// Tests that <c>await using (holder.Driver)</c>, whose receiver is neither a simple identifier nor a <c>this.</c> member, is not tracked.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingStatement_WithOtherMemberAccessExpression_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class Holder
                {
                    public BiDiDriver Driver { get; } = new();
                }

                public class TestClass
                {
                    public async Task TestMethod(Holder holder)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using (holder.Driver)
                        {
                            await holder.Driver.StartAsync("ws://localhost:9222");
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeAsync_WithStopAsyncEarlierInAnOuterBlock_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, bool disposed)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        if (!disposed)
                        {
                            await driver.StopAsync();
                            try
                            {
                                await driver.DisposeAsync();
                            }
                            catch (Exception)
                            {
                            }
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }


    [Fact]
    public async Task DisposeAsync_WithStopAsyncThroughNullForgivingOrConditionalReceiver_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private BiDiDriver? driver;

                    public async Task NullForgiving()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await this.driver!.StopAsync();
                        await this.driver.DisposeAsync();
                    }

                    public async Task Conditional(BiDiDriver? local)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await (local?.StopAsync() ?? Task.CompletedTask);
                        await local!.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeAsync_WithStopAsyncOnAnotherConditionalReceiver_ReportsWarning()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, BiDiDriver? other)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await (other?.StopAsync() ?? Task.CompletedTask);
                        await {|#0:driver!.DisposeAsync()|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("driver"));
    }

    [Fact]
    public async Task DisposeAsync_OnConsumerModuleHostWithoutLifecycle_NoDiagnostic()
    {
        // A consumer's IBiDiModuleHost that is also IAsyncDisposable has no StopAsync to call.
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class FakeHost : IBiDiModuleHost, IAsyncDisposable
                {
                    public Task<T> ExecuteCommandAsync<T>(CommandParameters<T> commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
                        where T : CommandResult => throw new NotImplementedException();

                    public Task<T> ExecuteCommandAsync<T>(CommandParameters commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
                        where T : CommandResult => throw new NotImplementedException();

                    public void RegisterEvent<T>(string eventName, Func<EventInfo<T>, Task> eventInvoker)
                    {
                    }

                    public void RegisterEventPrefix<T>(string eventNamePrefix, Func<EventInfo<T>, Task> eventInvoker)
                    {
                    }

                    public void RegisterTypeInfoResolver(System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver resolver)
                    {
                    }

                    public ValueTask DisposeAsync() => default;
                }

                public class TestClass
                {
                    public async Task TestMethod(FakeHost explicitlyDisposed)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using FakeHost declared = new FakeHost();
                        await using (FakeHost statement = new FakeHost())
                        {
                        }

                        await using (explicitlyDisposed)
                        {
                        }

                        await explicitlyDisposed.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a disposal without a stop is not reported where no error behavior is set, as it then loses nothing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_WithNoErrorBehaviorSet_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await using BiDiDriver other = new();
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeAsync_WithConsumerEnumNamedTransportErrorBehavior_NoDiagnostic()
    {
        // Only the library's TransportErrorBehavior.Collect makes DisposeAsync discard errors.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public enum TransportErrorBehavior
                {
                    Ignore,
                    Collect,
                }

                public class Settings
                {
                    public TransportErrorBehavior ProtocolErrorBehavior { get; set; }
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, Settings settings)
                    {
                        settings.ProtocolErrorBehavior = TransportErrorBehavior.Collect;
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }


    [Fact]
    public async Task DisposeAsync_InNestedFunction_IsJudgedByThatFunctionAlone()
    {
        // A StopAsync written before the function is declared says nothing about when the function runs.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new BiDiDriver();

                    public async Task StoppedOutside()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await this.driver.StopAsync();
                        Func<Task> expressionLambda = async () => await {|#0:this.driver.DisposeAsync()|};
                        Func<Task> blockLambda = async () => { await {|#1:this.driver.DisposeAsync()|}; };
                        async Task LocalFunction() => await {|#2:this.driver.DisposeAsync()|};
                        await expressionLambda();
                        await blockLambda();
                        await LocalFunction();
                    }

                    public async Task StoppedInside()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        Func<Task> cleanup = async () =>
                        {
                            await this.driver.StopAsync();
                            await this.driver.DisposeAsync();
                        };
                        await cleanup();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("driver"),
            new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(1).WithArguments("driver"),
            new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(2).WithArguments("driver"));
    }

    /// <summary>
    /// Tests that a stop is matched to its disposal when either names the driver in parentheses or under a cast.
    /// </summary>
    /// <param name="stop">The statement that stops the driver.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await (this.driver).StopAsync();")]
    [InlineData("await (this).driver.StopAsync();")]
    [InlineData("await ((IBiDiDriverLifecycleManager)this.driver).StopAsync();")]
    public async Task DisposeAsync_WithStopAsyncThroughWrappedReceiver_NoDiagnostic(string stop)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(
            CreateWrappedReceiverSource($"{stop} await this.driver.DisposeAsync();"));
    }

    /// <summary>
    /// Tests that a disposal without a stop is reported when it names the driver in parentheses.
    /// </summary>
    /// <param name="disposal">The statement that disposes the driver, with the reported part marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await {|#0:(this.driver).DisposeAsync()|};")]
    [InlineData("await using ({|#0:(this.driver)|}) { }")]
    public async Task DisposeAsync_ThroughWrappedReceiverWithoutStopAsync_ReportsWarning(string disposal)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(
            CreateWrappedReceiverSource(disposal),
            new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("driver"));
    }

    private static string CreateWrappedReceiverSource(string statements)
    {
        return $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new BiDiDriver();

                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        {{statements}}
                    }
                }
            }
            """;
    }

    /// <summary>
    /// Tests that a stop whose receiver may be the driver counts as a stop, whichever expression chooses the
    /// receiver.
    /// </summary>
    /// <param name="receiver">The conditional receiver, with its member access operator.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("useFirst ? first : other")]
    [InlineData("useFirst ? other : first")]
    [InlineData("first ?? other")]
    [InlineData("other ?? first")]
    [InlineData("first as BiDiDriver")]
    [InlineData("useFirst switch { true => first, _ => other }")]
    public async Task DisposeAsyncAfterStopThroughAnotherReceiver_NoDiagnostic(string receiver)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool useFirst, BiDiDriver other, string url)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver first = new();
                        await ({{receiver}}).StopAsync();
                        await first.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a stop on a chosen receiver that is never the driver does not count.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsyncAfterStopOfOtherDriver_ReportsDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool useFirst, BiDiDriver other, string url)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver first = new();
                        await (useFirst ? other : null)!.StopAsync();
                        await {|#0:first.DisposeAsync()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("first");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that stopping one driver does not count for another variable of the same name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_WhenEarlierVariableOfSameNameIsStopped_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver other, string url)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        {
                            BiDiDriver driver = new();
                            await driver.StopAsync();
                            await driver.DisposeAsync();
                        }

                        {
                            BiDiDriver driver = new();
                            await driver.StartAsync(url);
                            await {|#0:driver.DisposeAsync()|};
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a derived driver's own overload is not taken for the library method whose name it shares.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OwnDisposeAsyncOverload_NoDiagnostic()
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
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        CustomDriver driver = new();
                        await driver.StartAsync(url);
                        await driver.DisposeAsync(true);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    [Theory]
    [InlineData("await using ({|#0:driver|}.ConfigureAwait(false)) { await driver.StartAsync(url); }")]
    [InlineData("await using (({|#0:this.field|}.ConfigureAwait(false))) { await this.field.StartAsync(url); }")]
    [InlineData("await using (ConfiguredAsyncDisposable resource = {|#0:driver|}.ConfigureAwait(false)) { await driver.StartAsync(url); }")]
    [InlineData("await using ConfiguredAsyncDisposable resource = {|#0:driver|}.ConfigureAwait(false); await driver.StartAsync(url);")]
    [InlineData("await (driver?{|#0:.DisposeAsync()|} ?? default);")]
    [InlineData("await (this.field?{|#0:.DisposeAsync()|} ?? default);")]
    public async Task ConfiguredOrConditionalDisposalWithoutStopAsync_ReportsWarning(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using System.Runtime.CompilerServices;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, string url)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        {{statements}}
                    }

                    private readonly BiDiDriver field = new();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0));
    }

    [Theory]
    [InlineData("await using (driver.ConfigureAwait(false)) { await driver.StopAsync(); }")]
    [InlineData("await using (ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false)) { await driver.StopAsync(); }")]
    [InlineData("await using ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false); await driver.StopAsync();")]
    [InlineData("await using (new BiDiDriver().ConfigureAwait(false)) { }")]
    [InlineData("await using (stream.ConfigureAwait(false)) { }")]
    [InlineData("static BiDiDriver Create() => new(); await using (Create()) { }")]
    [InlineData("await driver.StopAsync(); await (driver?.DisposeAsync() ?? default);")]
    [InlineData("await (stream?.DisposeAsync() ?? default);")]
    public async Task ConfiguredOrConditionalDisposalAfterStopAsync_ReportsNothing(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using System.IO;
            using System.Runtime.CompilerServices;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, Stream stream)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        {{statements}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a call that binds to no method, as while its arguments are being typed, is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsyncBoundToNoMethod_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver)
                {
                    new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                    await driver.{|CS1501:DisposeAsync|}(1);
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a Collect behavior assigned to a property written in parentheses is seen.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_WithCollectBehaviorAssignedInParentheses_ReportsCollectWarning()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            public class TestClass
            {
                public async Task TestMethod()
                {
                    BiDiDriver driver = new();
                    (driver.TransportConfiguration.EventHandlerExceptionBehavior) = TransportErrorBehavior.Collect;
                    await driver.StartAsync("ws://localhost:9222");
                    await driver.DisposeAsync();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithSpan(12, 15, 12, 36).WithArguments("driver"));
    }
}
