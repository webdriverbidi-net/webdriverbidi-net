// <copyright file="BiDiDriver024AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver024 analyzer, which flags a second StartAsync call on a driver, stopped
/// in between or not.
/// </summary>
public class BiDiDriver024AnalyzerTests
{
    [Fact]
    public async Task SecondStartAsync_WithoutStopAsync_ReportsError()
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
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await {|#0:driver.StartAsync("ws://localhost:9222")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SingleStartAsync_ThenCommand_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.ExecuteCommandAsync(new StatusCommandParameters());
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartStopStart_ReportsError()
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
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.StopAsync();
                        await {|#0:driver.StartAsync("ws://localhost:9222")|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
                .WithLocation(0)
                .WithMessage("StartAsync() has already been called on this BiDiDriver. A driver serves one session, so calling StartAsync() again throws, even after StopAsync(). Create a new driver to connect again."));
    }

    [Fact]
    public async Task StartAsyncInsideNestedFunction_NotCountedAsDuplicate()
    {
        string testCode = """
            using WebDriverBiDi;
            using System;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");

                        // A StartAsync inside a nested function runs when the delegate is invoked, not
                        // here, so it must not be treated as a second start of the driver.
                        Func<Task> reconnect = async () => await driver.StartAsync("ws://localhost:9222");
                        await reconnect();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncInMutuallyExclusiveIfElseBranches_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool useLocal)
                    {
                        BiDiDriver driver = new();
                        if (useLocal)
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        else
                        {
                            await driver.StartAsync("ws://remotehost:9222");
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncInMutuallyExclusiveSwitchSections_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int endpoint)
                    {
                        BiDiDriver driver = new();
                        switch (endpoint)
                        {
                            case 1:
                                await driver.StartAsync("ws://localhost:9222");
                                break;
                            default:
                                await driver.StartAsync("ws://remotehost:9222");
                                break;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncAfterBothIfElseBranchesStarted_ReportsError()
    {
        // The driver is started on every path through the if/else, so a subsequent
        // StartAsync is a definite duplicate.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool useLocal)
                    {
                        BiDiDriver driver = new();
                        if (useLocal)
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        else
                        {
                            await driver.StartAsync("ws://remotehost:9222");
                        }

                        await {|#0:driver.StartAsync("ws://localhost:9222")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DuplicateStartAsyncWithinSameBranch_ReportsError()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool useLocal)
                    {
                        BiDiDriver driver = new();
                        if (useLocal)
                        {
                            await driver.StartAsync("ws://localhost:9222");
                            await {|#0:driver.StartAsync("ws://localhost:9222")|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task StartAsyncAfterConditionalStart_NoDiagnostic()
    {
        // The driver is started on only one of the paths through the if, so the later
        // StartAsync is not a definite duplicate; the analyzer deliberately reports only
        // duplicates that occur on every path, because flagging "started on some path"
        // would break correct conditional start patterns at Error severity.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool alreadyConnected)
                    {
                        BiDiDriver driver = new();
                        if (alreadyConnected)
                        {
                            await driver.StopAsync();
                        }

                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncAfterSwitchWithoutDefault_NoDiagnostic()
    {
        // A switch with no default section may match nothing, so a StartAsync inside one of
        // its sections does not definitely start the driver, and a StartAsync after the
        // switch is not a definite duplicate.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int endpoint)
                    {
                        BiDiDriver driver = new();
                        switch (endpoint)
                        {
                            case 1:
                                await driver.StartAsync("ws://localhost:9222");
                                break;
                        }

                        await driver.StartAsync("ws://remotehost:9222");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncAfterElseIfChainCoveringAllPaths_ReportsError()
    {
        // An else-if chain arrives at the branch walker as an else clause whose statement is
        // itself an if statement. Every path through the chain starts the driver, so a
        // subsequent StartAsync is a definite duplicate.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int endpoint)
                    {
                        BiDiDriver driver = new();
                        if (endpoint == 1)
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        else if (endpoint == 2)
                        {
                            await driver.StartAsync("ws://remotehost:9222");
                        }
                        else
                        {
                            await driver.StartAsync("ws://fallbackhost:9222");
                        }

                        await {|#0:driver.StartAsync("ws://localhost:9222")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task StartAsyncInsideEveryNestedFunctionKind_NotCountedAsDuplicate()
    {
        // Each nested-function kind — simple lambda, anonymous method, and local function —
        // runs when its delegate is invoked, not at its textual position, so a StartAsync in
        // any of them must not be treated as a second start of the driver.
        string testCode = """
            using WebDriverBiDi;
            using System;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");

                        Func<object, Task> viaSimpleLambda = x => driver.StartAsync("ws://localhost:9222");
                        Func<Task> viaAnonymousMethod = delegate { return driver.StartAsync("ws://localhost:9222"); };
                        Task ViaLocalFunction() => driver.StartAsync("ws://localhost:9222");

                        await viaSimpleLambda(driver);
                        await viaAnonymousMethod();
                        await ViaLocalFunction();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task NonDriverInvocationsAndDeclarations_NoDiagnostic()
    {
        string testCode = """
            using System;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        int counter = 0;          // non-driver declaration
                        int uninitialized;        // declaration without initializer
                        uninitialized = counter;
                        NoOp();                   // invocation that is not a member access
                        _ = counter.ToString();   // member access on an untracked identifier
                        Console.WriteLine(uninitialized);
                    }

                    private void NoOp()
                    {
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncRetryInCatch_AfterStartInTry_NoDiagnostic()
    {
        // The catch runs only when the StartAsync in the try failed, so the retry is not
        // a duplicate and must not be reported at Error severity.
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
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        catch (WebDriverBiDiException)
                        {
                            await driver.StartAsync("ws://localhost:9223");
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncInCatch_DriverStartedBeforeTry_ReportsError()
    {
        // The driver was started before the try and nothing in the try stops it, so a
        // StartAsync in the catch is a duplicate on every path that reaches it.
        string testCode = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        try
                        {
                            await driver.ExecuteCommandAsync(new StatusCommandParameters());
                        }
                        catch (WebDriverBiDiException)
                        {
                            await {|#0:driver.StartAsync("ws://localhost:9222")|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAsyncAfterTryCatch_WhenEveryPathStarted_ReportsError()
    {
        // Both the try path and the catch path leave the driver started, so a StartAsync
        // after the try statement is a certain duplicate.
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
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        catch (WebDriverBiDiException)
                        {
                            await driver.StartAsync("ws://localhost:9223");
                        }

                        await {|#0:driver.StartAsync("ws://localhost:9224")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAsyncRetryInFilteredCatch_NoDiagnostic()
    {
        // Same as the plain catch retry, with an exception filter on the catch clause.
        string testCode = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool shouldRetry)
                    {
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        catch (WebDriverBiDiException) when (shouldRetry)
                        {
                            await driver.StartAsync("ws://localhost:9223");
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncInFinally_AfterStartInTry_NoDiagnostic()
    {
        // The finally may begin executing after any prefix of the try block, so the
        // StartAsync in the try may not have run; the StartAsync in the finally is not a
        // certain duplicate and must not be reported at Error severity.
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
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        catch (WebDriverBiDiException)
                        {
                        }
                        finally
                        {
                            await driver.StartAsync("ws://localhost:9223");
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncAfterTryFinally_ReportsError()
    {
        // With no catch clause, code after the try statement runs only when the try block
        // completed, so the driver is certainly started. The finally block runs on that path
        // too, and it does not stop the driver, so the second start is a duplicate.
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
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        finally
                        {
                        }

                        await {|#0:driver.StartAsync("ws://localhost:9223")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task DriverDeclaredInsideUsingBlock_DuplicateStart_ReportsError()
    {
        // Driver declarations inside nested blocks (here, a using block) are tracked the
        // same as top-level declarations.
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
                        using (System.IO.MemoryStream stream = new System.IO.MemoryStream())
                        {
                            BiDiDriver driver = new();
                            await driver.StartAsync("ws://localhost:9222");
                            await {|#0:driver.StartAsync("ws://localhost:9222")|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a driver declared by a classic <c>await using (T x = ...)</c> statement is tracked like one declared by a local declaration statement.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DriverDeclaredInClassicUsingStatement_DuplicateStart_ReportsError()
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
                        await using (BiDiDriver driver = new())
                        {
                            await driver.StartAsync("ws://localhost:9222");
                            await {|#0:driver.StartAsync("ws://localhost:9222")|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// Tests that a StartAsync after a switch whose every section, including a default section, starts the driver is reported: no path leaves the driver unstarted.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StartAsyncAfterSwitchWithDefaultStartingEverySection_ReportsError()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int endpoint)
                    {
                        BiDiDriver driver = new();
                        switch (endpoint)
                        {
                            case 1:
                                await driver.StartAsync("ws://localhost:9222");
                                break;
                            default:
                                await driver.StartAsync("ws://localhost:9223");
                                break;
                        }

                        await {|#0:driver.StartAsync("ws://localhost:9224")|};
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode, expected0);
    }
    [Fact]
    public async Task StartAsyncInConditionalExpressionArm_ThenStartAsync_NoDiagnostic()
    {
        // Only one arm of a conditional expression runs, so a start in one of them leaves the driver
        // started on some paths and not on others. Merging the arms the way if/else branches are
        // merged keeps the later start from being reported.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool connectNow)
                    {
                        BiDiDriver driver = new();
                        await (connectNow ? driver.StartAsync("ws://localhost:9222") : Task.CompletedTask);
                        await driver.StartAsync("ws://localhost:9223");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncInSwitchExpressionArm_ThenStartAsync_NoDiagnostic()
    {
        // The arms of a switch expression are mutually exclusive in the same way, including an arm
        // guarded by a when clause.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int mode)
                    {
                        BiDiDriver driver = new();
                        await (mode switch
                        {
                            1 when mode > 0 => driver.StartAsync("ws://localhost:9222"),
                            _ => Task.CompletedTask,
                        });
                        await driver.StartAsync("ws://localhost:9223");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncBeforeEmptySwitchExpression_ThenStartAsync_ReportsError()
    {
        // A switch expression with no arms always throws, so it contributes no path of its own and
        // leaves the state at the expression untouched: the driver is still started afterward.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int mode)
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
            #pragma warning disable CS8509
                        Task pending = mode switch { };
            #pragma warning restore CS8509
                        await pending;
                        await {|#0:driver.StartAsync("ws://localhost:9223")|};
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode, expected0);
    }

    [Fact]
    public async Task ReassignedFromConstructor_ThenStartAsync_NoDiagnostic()
    {
        // Assigning a new driver to the variable replaces the object the accumulated state describes.
        // Both the explicit and the target-typed construction produce a driver that is not started.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        driver = new BiDiDriver();
                        await driver.StartAsync("ws://localhost:9223");
                        driver = new();
                        await driver.StartAsync("ws://localhost:9224");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task ReassignedFromFactoryMethod_ThenStartAsync_NoDiagnostic()
    {
        // A driver that came from somewhere the walk cannot see has an unknown started state, so the
        // variable stops being tracked rather than being judged against the previous driver.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        driver = Create();
                        await driver.StartAsync("ws://localhost:9223");
                    }

                    private static BiDiDriver Create()
                    {
                        return new BiDiDriver();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task AssignmentsToOtherTargets_NoDiagnostic()
    {
        // An assignment whose target is not a tracked driver variable, whether it names something
        // else or is not a bare name at all, leaves the tracked state alone.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private int count;

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        int attempts = 0;
                        attempts = 1;
                        this.count = attempts;
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that rebinding the driver variable on one arm of a branch stops the tracking after the
    /// merge, so a start that follows the branch is not judged against the previous driver's history.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SecondStartAsync_AfterReassignmentInIfBranch_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool flag)
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        if (flag)
                        {
                            driver = CreateDriver();
                        }

                        await driver.StartAsync("ws://localhost:9222");
                    }

                    private static BiDiDriver CreateDriver()
                    {
                        return new BiDiDriver();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// A call reaches the shared walker whenever its receiver chain <em>roots</em> in a tracked
    /// driver, so a method named StartAsync on something the driver exposes arrives alongside the
    /// driver's own. Only the call on the driver itself is a start: treating the other as one would
    /// mark the driver started and report its first real StartAsync as a duplicate, at Error severity.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StartAsyncOnObjectReachedThroughDriver_DoesNotMarkDriverStarted()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TracingModule
                {
                    public Task StartAsync() => Task.CompletedTask;
                }

                public class CustomDriver : BiDiDriver
                {
                    public TracingModule Tracing { get; } = new TracingModule();
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        CustomDriver driver = new CustomDriver();
                        await driver.Tracing.StartAsync();
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task StartAsync_AfterStartInsideForLoop_NoDiagnostic()
    {
        // A for loop's body may run zero times, so a start inside it is not certainly in effect for the
        // start that follows the loop. The declaration, condition and incrementor of the loop are walked
        // as well, in their own positions.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string[] urls)
                    {
                        BiDiDriver driver = new();
                        for (int i = 0; i < urls.Length; i++)
                        {
                            await driver.StartAsync(urls[i]);
                            break;
                        }

                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task StartAsync_TwiceInsideLoopBody_ReportsError()
    {
        // Within one execution of the body the first start is certainly in effect, so the second is a
        // duplicate exactly as it would be in straight-line code.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string[] urls)
                    {
                        BiDiDriver driver = new();
                        foreach (string url in urls)
                        {
                            await driver.StartAsync(url);
                            await {|#0:driver.StartAsync(url)|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SecondStartAsync_GuardedByNegatedIsStarted_NoDiagnostic()
    {
        // The documented recovery: after a remote disconnect IsStarted is false and StartAsync
        // proceeds. The condition settles the state inside the arm, so this is not a second start.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        if (!driver.IsStarted)
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SecondStartAsync_InElseOfIsStartedGuard_NoDiagnostic()
    {
        // The unnegated spelling: the driver is started where the condition holds, so the else arm
        // is where it is not, and the start there is the first one on that path.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        if (driver.IsStarted)
                        {
                            await driver.Session.StatusAsync();
                        }
                        else
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SecondStartAsync_GuardedByUnrelatedConditions_StillReportsError()
    {
        // None of these conditions settles the driver's started state: a condition that is not a
        // member access, one whose member is not IsStarted, one whose receiver is not a bare
        // identifier, and one naming a driver this walk is not tracking. Each must leave the state
        // from before the branch in place, so the start inside is still a duplicate.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private BiDiDriver field = new();

                    public async Task TestMethod(bool flag, BiDiDriver untracked)
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        if (flag)
                        {
                            await {|#0:driver.StartAsync("ws://localhost:9222")|};
                        }

                        if (driver.DefaultCommandTimeout.TotalSeconds > 1)
                        {
                            await {|#1:driver.StartAsync("ws://localhost:9222")|};
                        }

                        if (this.field.IsStarted)
                        {
                            await {|#2:driver.StartAsync("ws://localhost:9222")|};
                        }

                        if (untracked.IsStarted)
                        {
                            await {|#3:driver.StartAsync("ws://localhost:9222")|};
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        for (int index = 0; index < 4; index++)
        {
            testState.ExpectedDiagnostics.Add(new DiagnosticResult(
                BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
                DiagnosticSeverity.Error)
                .WithLocation(index));
        }

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task StartAsyncInFinally_AfterStartInTryWithoutCatch_NoDiagnostic()
    {
        // The finally may run after an exception thrown by the StartAsync in the try, which leaves the
        // driver not started, so the StartAsync in the finally is not a certain duplicate.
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
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        finally
                        {
                            await driver.StartAsync("ws://localhost:9223");
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncAfterTryWhoseFinallyReplacesTheDriver_NoDiagnostic()
    {
        // The finally runs however the try ends, so the start that follows is on the new
        // driver.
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
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        try
                        {
                            await driver.Session.StatusAsync();
                        }
                        finally
                        {
                            driver = new BiDiDriver();
                        }

                        await driver.StartAsync("ws://localhost:9223");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncAfterCoalesceThatMayStart_NoDiagnostic()
    {
        // The right operand of ?? runs only when the left is null, so the first start may not have run and the second is not a certain duplicate. Walked straight through, it was reported at Error severity.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        Task pending = null;
                        await (pending ?? driver.StartAsync("ws://localhost:9222"));
                        await driver.StartAsync("ws://localhost:9223");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsyncAfterCoalesceAssignmentThatMayStart_NoDiagnostic()
    {
        // The right operand of ??= runs only when the variable is null, so the first start may not have run.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        Task pending = null;
                        pending ??= driver.StartAsync("ws://localhost:9222");
                        await pending;
                        await driver.StartAsync("ws://localhost:9223");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task SecondStartAsync_AfterDriverPassedToHelperThatStopsIt_NoDiagnostic()
    {
        // The helper may have stopped the driver, which this rule cannot see, so the second start may be the
        // documented stop-then-start recovery rather than a duplicate.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await StopHelperAsync(driver);
                        await driver.StartAsync("ws://localhost:9222");
                    }

                    private static async Task StopHelperAsync(BiDiDriver driver)
                    {
                        await driver.StopAsync();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SecondStartAsync_OnDriverNotHandedOff_ReportsErrorWhileHandedOffDriverIsNot()
    {
        // Only the name that is handed off stops being tracked; another driver in the same method is still judged.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver handedOff = new();
                        await handedOff.StartAsync("ws://localhost:9222");
                        await StopHelperAsync(handedOff);
                        await handedOff.StartAsync("ws://localhost:9222");

                        BiDiDriver kept = new();
                        await kept.StartAsync("ws://localhost:9223");
                        await {|#0:kept.StartAsync("ws://localhost:9223")|};
                    }

                    private static async Task StopHelperAsync(BiDiDriver driver)
                    {
                        await driver.StopAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that StartAsync calls made through wrapped receivers are starts of the driver itself, so a second
    /// one is a duplicate.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DuplicateStartAsyncThroughWrappedReceivers_ReportsError()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver? driver = new();
                        await driver!.StartAsync("ws://localhost:9222");
                        await (driver?{|#0:.StartAsync("ws://localhost:9222")|} ?? Task.CompletedTask);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyAnalyzerTest<BiDiDriver024_DuplicateStartAsyncAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }
    /// <summary>
    /// Tests that a name reused in a sibling scope for something that is not a driver is judged on its
    /// own, rather than against the state the earlier driver of that name left behind.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NameReusedInSiblingScopeForNonDriver_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public interface IHostLike
                {
                    Task StartAsync();
                }

                public class TestClass
                {
                    public async Task TestMethod(IHostLike host)
                    {
                        {
                            BiDiDriver d = new BiDiDriver();
                            await d.StartAsync("ws://localhost:9222");
                            await d.DisposeAsync();
                        }

                        {
                            IHostLike d = host;
                            await d.StartAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a start in a catch is not reported when the try replaced the driver and started the
    /// new one: the catch may be entered before that start, or after it failed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StartInCatch_AfterTryThatReplacesThenStarts_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync("ws://localhost:9222");
                        try
                        {
                            driver = new BiDiDriver();
                            await driver.StartAsync("ws://localhost:9223");
                        }
                        catch (WebDriverBiDiException)
                        {
                            await driver.StartAsync("ws://localhost:9224");
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a start in a catch is not reported when the try declares a driver of the same name in
    /// a nested scope: the name may refer to either driver when the catch is entered.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StartInCatch_AfterTryThatRedeclaresTheName_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync("ws://localhost:9222");
                        try
                        {
                            {
                                BiDiDriver driver2 = new BiDiDriver();
                                driver = driver2;
                            }
                        }
                        catch (WebDriverBiDiException)
                        {
                            await driver.StartAsync("ws://localhost:9223");
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a name reused for a non-driver local in an inner scope drops the tracked driver.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NameRedeclaredAsNonDriverInSameMethod_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver d = new BiDiDriver();
                        await d.StartAsync("ws://localhost:9222");
                        {
                            string d2 = "not a driver";
                            System.Console.WriteLine(d2);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a driver constructed from a transport the calling code holds is not tracked: the
    /// transport can be connected directly, which is a start this walk cannot see.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DriverConstructedFromTransport_TwoStarts_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Connection connection)
                    {
                        Transport transport = new Transport(connection);
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(10), transport);
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.StartAsync("ws://localhost:9223");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task SameNameForEachVariableAfterStartedSiblingLocal_ReportsNothing()
    {
        // The loop variable reuses the name of a started driver in a sibling block, whose state does not apply to it.
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, List<BiDiDriver> drivers)
                    {
                        {
                            BiDiDriver driver = new BiDiDriver();
                            await driver.StartAsync(url);
                        }

                        foreach (BiDiDriver driver in drivers)
                        {
                            await driver.StartAsync(url);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task SameNameDeconstructedForEachVariableAfterStartedSiblingLocal_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public record Pair(BiDiDriver Driver, int Index);

                    public async Task TestMethod(string url, List<Pair> pairs)
                    {
                        {
                            BiDiDriver driver = new BiDiDriver();
                            await driver.StartAsync(url);
                        }

                        foreach ((BiDiDriver driver, int index) in pairs)
                        {
                            await driver.StartAsync(url);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task SameNamePatternVariableAfterStartedSiblingLocal_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, object candidate)
                    {
                        {
                            BiDiDriver driver = new BiDiDriver();
                            await driver.StartAsync(url);
                        }

                        {
                            if (candidate is BiDiDriver driver)
                            {
                                await driver.StartAsync(url);
                            }
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_GuardedByEquivalentNotStartedTests_ReportsNothing()
    {
        // Each condition proves the driver is not started where it holds, however the test is spelled.
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        if (driver.IsStarted == false)
                        {
                            await driver.StartAsync(url);
                        }

                        if (driver.IsStarted != true)
                        {
                            await driver.StartAsync(url);
                        }

                        if (driver.IsStarted is false)
                        {
                            await driver.StartAsync(url);
                        }

                        if (driver.IsStarted is not true)
                        {
                            await driver.StartAsync(url);
                        }

                        if ((!driver.IsStarted))
                        {
                            await driver.StartAsync(url);
                        }

                        while (!driver.IsStarted)
                        {
                            await driver.StartAsync(url);
                        }

                        for (; !driver.IsStarted;)
                        {
                            await driver.StartAsync(url);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_GuardedByEquivalentStartedTests_ReportsError()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        if (driver.IsStarted == true)
                        {
                            await {|#0:driver.StartAsync(url)|};
                        }

                        if (driver.IsStarted is true)
                        {
                            await {|#1:driver.StartAsync(url)|};
                        }

                        if (driver.IsStarted != false)
                        {
                            await {|#2:driver.StartAsync(url)|};
                        }

                        if (driver.IsStarted is not false)
                        {
                            await {|#3:driver.StartAsync(url)|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0);

        DiagnosticResult expected1 = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(1);

        DiagnosticResult expected2 = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(2);

        DiagnosticResult expected3 = new DiagnosticResult(
            BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(3);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode, expected0, expected1, expected2, expected3);
    }

    [Fact]
    public async Task StartAsync_GuardedByUnrecognizedIsStartedTests_ReportsNothing()
    {
        // A test of IsStarted the walk cannot read may establish either state, so the driver stops being tracked
        // rather than keeping the state from before the test.
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private const bool Started = true;

                    public async Task TestMethod(string url, bool flag)
                    {
                        BiDiDriver first = new BiDiDriver();
                        await first.StartAsync(url);
                        if (first.IsStarted == flag)
                        {
                            await first.StartAsync(url);
                        }

                        BiDiDriver second = new BiDiDriver();
                        await second.StartAsync(url);
                        if (second.IsStarted is Started)
                        {
                            await second.StartAsync(url);
                        }

                        BiDiDriver third = new BiDiDriver();
                        await third.StartAsync(url);
                        if (third.IsStarted is not Started)
                        {
                            await third.StartAsync(url);
                        }

                        BiDiDriver fourth = new BiDiDriver();
                        await fourth.StartAsync(url);
                        if (fourth.IsStarted is var state)
                        {
                            await fourth.StartAsync(url);
                        }

                        BiDiDriver fifth = new BiDiDriver();
                        await fifth.StartAsync(url);
                        if (fifth.IsStarted is not (true))
                        {
                            await fifth.StartAsync(url);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_GuardedByConditionsReadingIsStarted_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool flag, List<string> items)
                    {
                        BiDiDriver first = new BiDiDriver();
                        await first.StartAsync(url);
                        if (first.IsStarted && flag)
                        {
                            await first.StartAsync(url);
                        }

                        BiDiDriver second = new BiDiDriver();
                        await second.StartAsync(url);
                        if (second?.IsStarted == true)
                        {
                            await second.StartAsync(url);
                        }

                        BiDiDriver third = new BiDiDriver();
                        await third.StartAsync(url);
                        if (items?[0] == "ready" || !third.IsStarted)
                        {
                            await third.StartAsync(url);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task DriverReassignedToOneConstructedFromTransport_TwoStarts_ReportsNothing()
    {
        // As for a driver declared over a transport, its state follows the transport, which the walk does not see.
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(Connection connection, string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        Transport transport = new Transport(connection);
                        driver = new BiDiDriver(TimeSpan.FromSeconds(10), transport);
                        await driver.StartAsync(url);
                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_AfterLoopLeftOnceNotStarted_ReportsNothing()
    {
        // Each loop is left when its condition is false, so the driver it tests is not started after it.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver first = new BiDiDriver();
                        await first.StartAsync(url);
                        while (first.IsStarted)
                        {
                            await Task.Delay(500);
                        }

                        await first.StartAsync(url);

                        BiDiDriver second = new BiDiDriver();
                        await second.StartAsync(url);
                        for (; second.IsStarted;)
                        {
                            await Task.Delay(500);
                        }

                        await second.StartAsync(url);

                        BiDiDriver third = new BiDiDriver();
                        await third.StartAsync(url);
                        do
                        {
                            await Task.Delay(500);
                        }
                        while (third.IsStarted);

                        await third.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_AfterLoopLeftOnceStarted_ReportsErrorUnlessBodyLeavesEarly()
    {
        // A loop left only once its condition finds the driver started leaves it started. A break of the loop's own
        // leaves without the test; a break of a nested switch or loop does not.
        string testCode = """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool flag, int value, List<int> items)
                    {
                        BiDiDriver waited = new BiDiDriver();
                        await waited.StartAsync(url);
                        while (!waited.IsStarted)
                        {
                            await Task.Delay(500);
                        }

                        await {|#0:waited.StartAsync(url)|};

                        BiDiDriver broken = new BiDiDriver();
                        await broken.StartAsync(url);
                        while (!broken.IsStarted)
                        {
                            if (flag)
                            {
                                break;
                            }
                        }

                        await broken.StartAsync(url);

                        BiDiDriver switched = new BiDiDriver();
                        await switched.StartAsync(url);
                        while (!switched.IsStarted)
                        {
                            switch (value)
                            {
                                case 1:
                                    break;
                            }
                        }

                        await {|#1:switched.StartAsync(url)|};

                        BiDiDriver nested = new BiDiDriver();
                        await nested.StartAsync(url);
                        while (!nested.IsStarted)
                        {
                            foreach (int item in items)
                            {
                                break;
                            }
                        }

                        await {|#2:nested.StartAsync(url)|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0),
            new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1),
            new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(2));
    }

    [Fact]
    public async Task StartAsync_GuardedByWrappedOrPatternIsStartedTests_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver forgiven = new BiDiDriver();
                        await forgiven.StartAsync(url);
                        if (!forgiven!.IsStarted)
                        {
                            await forgiven.StartAsync(url);
                        }

                        BiDiDriver cast = new BiDiDriver();
                        await cast.StartAsync(url);
                        if (!((BiDiDriver)cast).IsStarted)
                        {
                            await cast.StartAsync(url);
                        }

                        BiDiDriver parenthesized = new BiDiDriver();
                        await parenthesized.StartAsync(url);
                        if (!(parenthesized).IsStarted)
                        {
                            await parenthesized.StartAsync(url);
                        }

                        BiDiDriver matched = new BiDiDriver();
                        await matched.StartAsync(url);
                        if (matched is { IsStarted: false })
                        {
                            await matched.StartAsync(url);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_GuardedByIsStartedInExpressionsSwitchesAndFilters_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, int value, Func<Task> operation)
                    {
                        BiDiDriver conditional = new BiDiDriver();
                        await conditional.StartAsync(url);
                        await (conditional.IsStarted ? Task.CompletedTask : conditional.StartAsync(url));

                        BiDiDriver logicalAnd = new BiDiDriver();
                        await logicalAnd.StartAsync(url);
                        _ = !logicalAnd.IsStarted && logicalAnd.StartAsync(url).IsCompleted;

                        BiDiDriver logicalOr = new BiDiDriver();
                        await logicalOr.StartAsync(url);
                        _ = logicalOr.IsStarted || logicalOr.StartAsync(url).IsCompleted;

                        BiDiDriver coalesced = new BiDiDriver();
                        await coalesced.StartAsync(url);
                        _ = (coalesced?.IsStarted ?? coalesced!.StartAsync(url).IsCompleted) as bool?;

                        BiDiDriver switched = new BiDiDriver();
                        await switched.StartAsync(url);
                        switch (switched.IsStarted)
                        {
                            case false:
                                await switched.StartAsync(url);
                                break;
                        }

                        BiDiDriver labeled = new BiDiDriver();
                        await labeled.StartAsync(url);
                        switch (value)
                        {
                            case 1 when !labeled.IsStarted:
                                await labeled.StartAsync(url);
                                break;
                        }

                        BiDiDriver arm = new BiDiDriver();
                        await arm.StartAsync(url);
                        await (value switch
                        {
                            1 when !arm.IsStarted => arm.StartAsync(url),
                            _ => Task.CompletedTask,
                        });

                        BiDiDriver governed = new BiDiDriver();
                        await governed.StartAsync(url);
                        await (governed.IsStarted switch
                        {
                            false => governed.StartAsync(url),
                            _ => Task.CompletedTask,
                        });

                        BiDiDriver filtered = new BiDiDriver();
                        await filtered.StartAsync(url);
                        try
                        {
                            await operation();
                        }
                        catch (Exception) when (!filtered.IsStarted)
                        {
                            await filtered.StartAsync(url);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_InCatch_ReportedOnlyWhenTryCannotDisposeDriver()
    {
        // A wrapped DisposeAsync on the driver may run before the catch; one on another driver reached through a member
        // chain leaves this one started.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private BiDiDriver Other { get; } = new BiDiDriver();

                    public async Task TestMethod(string url)
                    {
                        BiDiDriver forgiven = new BiDiDriver();
                        await forgiven.StartAsync(url);
                        try
                        {
                            await forgiven!.DisposeAsync();
                        }
                        catch
                        {
                            await forgiven.StartAsync(url);
                        }

                        BiDiDriver conditional = new BiDiDriver();
                        await conditional.StartAsync(url);
                        try
                        {
                            await (conditional?.DisposeAsync() ?? default);
                        }
                        catch
                        {
                            await conditional!.StartAsync(url);
                        }

                        BiDiDriver unaffected = new BiDiDriver();
                        await unaffected.StartAsync(url);
                        try
                        {
                            await this.Other.DisposeAsync();
                        }
                        catch
                        {
                            await {|#0:unaffected.StartAsync(url)|};
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0));
    }

    [Fact]
    public async Task StartAsync_OnFieldOrPatternVariableSharingNameOfEarlierLocal_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private BiDiDriver driver = new BiDiDriver();

                    public async Task TestMethod(string url, object candidate)
                    {
                        {
                            BiDiDriver driver = new BiDiDriver();
                            await driver.StartAsync(url);
                        }

                        await driver.StartAsync(url);

                        {
                            BiDiDriver other = new BiDiDriver();
                            await other.StartAsync(url);
                        }

                        switch (candidate)
                        {
                            case BiDiDriver other:
                                await other.StartAsync(url);
                                break;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_AfterLoopOrSwitchLeftByBreakBeforeStart_ReportsNothing()
    {
        // A break leaves a loop or a switch with the state it is reached with, so the start that follows the break has not
        // certainly run.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task DoBreak(string url, bool skip)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        do
                        {
                            if (skip)
                            {
                                break;
                            }

                            await driver.StartAsync(url);
                        }
                        while (false);

                        await driver.StartAsync(url);
                    }

                    public async Task SwitchBreak(string url, int kind, bool skip)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        switch (kind)
                        {
                            case 1:
                                if (skip)
                                {
                                    break;
                                }

                                await driver.StartAsync(url);
                                break;
                            default:
                                await driver.StartAsync(url);
                                break;
                        }

                        await driver.StartAsync(url);
                    }

                    public async Task Goto(string url, bool skip)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        if (skip)
                        {
                            goto start;
                        }

                        await driver.StartAsync(url);
                        return;
                    start:
                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_AfterRetryLoopLeftByBreakOnceStarted_ReportsError()
    {
        // The loop is left through the break after a start, or through a condition that finds the driver started.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        while (!driver.IsStarted)
                        {
                            try
                            {
                                await driver.StartAsync(url);
                                break;
                            }
                            catch (TimeoutException)
                            {
                            }
                        }

                        await {|#0:driver.StartAsync(url)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAsync_OnAliasOfDriverStoppedThroughItsOtherName_ReportsNothing()
    {
        // What is done through either name of a driver happens to both, so the name a driver is given is not tracked
        // either.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, BiDiDriver? preferred)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        BiDiDriver chosen = preferred ?? driver;
                        await chosen.StartAsync(url);
                        await driver.StopAsync();
                        await chosen.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_UnderBranchInLoopThatReplacesTheDriver_ReportsNothing()
    {
        // A start under a branch in a loop body may first run on a later iteration, which an earlier one entered with the
        // new driver.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, int count)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        for (int i = 0; i < count; i++)
                        {
                            if (i > 0)
                            {
                                await driver.StartAsync(url);
                            }

                            driver = new BiDiDriver();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAsync_OnEveryIterationOfLoopEnteredStarted_ReportsError()
    {
        // A start that every iteration makes runs on the first, with the driver started.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, int count)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        for (int i = 0; i < count; i++)
                        {
                            await {|#0:driver.StartAsync(url)|};
                            await driver.StopAsync();
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a driver is no longer tracked once an extension-block member receives it, because the member may stop it.
    /// </summary>
    /// <param name="statement">The statement that uses the extension member.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await driver.StopQuietlyAsync();")]
    [InlineData("await driver.Stopped;")]
    [InlineData("await RunAsync(driver.StopQuietlyAsync);")]
    public async Task StartAsync_AfterExtensionMemberStop_NoDiagnostic(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public static class DriverExtensions
                {
                    extension(BiDiDriver driver)
                    {
                        public Task Started => driver.StartAsync("ws://localhost:9222");

                        public Task StartWithRetryAsync(string url) => driver.StartAsync(url);

                        public Task Stopped => driver.StopAsync();

                        public Task StopQuietlyAsync() => driver.StopAsync();
                    }

                    public static Task ConnectAsync(this BiDiDriver driver) => driver.StartAsync("ws://localhost:9222");
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        {{statement}}
                        await driver.StartAsync("ws://localhost:9222");
                    }

                    private static Task RunAsync(Func<Task> action) => action();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a stop through one arm of a conditional receiver may have stopped the driver.
    /// </summary>
    /// <param name="receiver">The conditional receiver, with its member access operator.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("(useFirst ? first : other).")]
    [InlineData("(useFirst ? first : other)!.")]
    [InlineData("(useFirst ? other : (first))?.")]
    public async Task StartAfterStopThroughConditionalReceiver_NoDiagnostic(string receiver)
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
                        BiDiDriver first = new();
                        await first.StartAsync(url);
                        await {{receiver}}StopAsync();
                        await first.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(testCode);
    }
}
