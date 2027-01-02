// <copyright file="BiDiDriver020AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver020 analyzer.
/// </summary>
public class BiDiDriver020AnalyzerTests
{
    [Fact]
    public async Task WaitForAsync_WithoutStartCapturing_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        Task[] tasks = await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task WaitForCapturedTasksAsync_WithoutStartCapturing_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        await {|#0:observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(10))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksCompleteAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task WaitForAsync_AfterStartCapturing_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitForCapturedTasksAsync_AfterStartCapturing_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        bool occurred = await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitForAsync_AfterStopCapturing_ReportsError()
    {
        // StartCapturing then StopCapturing leaves no active session.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        observer.StopCapturingTasks();
                        Task[] tasks = await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task WaitForAsync_AfterStopAndRestart_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        Task[] first = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                        observer.StartCapturingTasks();
                        Task[] second = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task MultipleObservers_OnlyOneWithoutStartCapturing_ReportsOneError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> obs1 = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        EventObserver<NavigationEventArgs> obs2 = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        obs1.StartCapturingTasks();
                        Task[] tasks1 = await obs1.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                        Task[] tasks2 = await {|#0:obs2.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "obs2");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task ObserverPassedAsParameter_NoDiagnostic()
    {
        // Parameter-passed observers are not tracked; we can't know their capture state.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(EventObserver<NavigationEventArgs> observer)
                    {
                        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task MethodWithoutBody_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public interface ITestInterface
                {
                    Task TestMethod();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task TakeCapturedTasks_WithoutStartCapturing_NoDiagnostic()
    {
        // TakeCapturedTasks is synchronous and returns empty when no session is active — not an error.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        Task[] tasks = observer.TakeCapturedTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task BothWaitMethods_WithoutStartCapturing_ReportsTwoErrors()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        Task[] tasks = await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                        bool ok = await {|#1:observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(10))|};
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        DiagnosticResult expected1 = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(1)
            .WithArguments("WaitForCapturedTasksCompleteAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected0, expected1);
    }

    /// <summary>
    /// Tests that an invocation whose expression is a bare identifier rather than a member access is
    /// skipped while scanning a method for capture-session calls.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonMemberAccessInvocation_IsSkipped()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private static void Helper() { }

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();

                        // Invocation whose expression is a bare identifier, not a member access.
                        Helper();

                        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitForCapturedTasksAsync_InsideLambdaDeclaredBeforeStartCapturing_NoDiagnostic()
    {
        // The WaitForCapturedTasksAsync call lives inside a lambda whose body runs only when the
        // delegate is invoked, after StartCapturingTasks has been called. Because the walk must not
        // descend into nested-function bodies, the call is not judged against the textual position of
        // the lambda declaration (which precedes StartCapturingTasks), so no diagnostic is reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        Func<Task> waiter = async () => await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                        observer.StartCapturingTasks();
                        await waiter();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task StopCapturingInThenBranch_WaitInElseBranch_NoDiagnostic()
    {
        // The branches are mutually exclusive: the else branch runs only when the capture
        // session was not stopped, so the wait there is valid and must not be reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool shouldStop)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        if (shouldStop)
                        {
                            observer.StopCapturingTasks();
                        }
                        else
                        {
                            await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task ConditionalStartCapturing_WaitAfterBranch_NoDiagnostic()
    {
        // A capture session is active on at least one path through the branch, so the
        // wait after it is not certain to fail and must not be reported at Error severity.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool shouldCapture)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        if (shouldCapture)
                        {
                            observer.StartCapturingTasks();
                        }

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterBranchWhereNoPathStartsCapturing_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool condition)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        if (condition)
                        {
                            Console.WriteLine("then branch");
                        }
                        else
                        {
                            Console.WriteLine("else branch");
                        }

                        await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartCapturingInSwitchSection_WaitAfterSwitch_NoDiagnostic()
    {
        // A capture session is active on at least one path through the switch, so the
        // wait after it must not be reported at Error severity.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int mode)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        switch (mode)
                        {
                            case 0:
                                observer.StartCapturingTasks();
                                break;
                            default:
                                break;
                        }

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartCapturingBeforeSwitch_ConditionalStopInSection_WaitAfterSwitch_NoDiagnostic()
    {
        // The capture session was started before the switch and is stopped on only one
        // path through it, so the wait after the switch is not certain to fail and must
        // not be reported at Error severity.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int mode)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        switch (mode)
                        {
                            case 0:
                                observer.StopCapturingTasks();
                                break;
                        }

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitInsideIfCondition_WithoutStartCapturing_ReportsError()
    {
        // Invocations in the branch condition execute unconditionally, before either
        // branch, so a wait there is judged against the state at the branch point.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        if (await {|#0:observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(10))|})
                        {
                            Console.WriteLine("completed");
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksCompleteAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task ObserverDeclaredInsideTryBlock_WaitWithoutStart_ReportsError()
    {
        // Observer declarations inside nested blocks (here, a try block) are tracked the
        // same as top-level declarations.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        try
                        {
                            EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                            await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                        }
                        finally
                        {
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that an observer declared by a classic <c>using (T x = ...)</c> statement is tracked like one declared by a local declaration statement.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task WaitInsideClassicUsingStatementDeclaration_WithoutStartCapturing_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        using (EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { }))
                        {
                            await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected0);
    }

    [Fact]
    public async Task WaitAfterObserverPassedToHelper_NoDiagnostic()
    {
        // The helper may open the session, which this rule's textual walk cannot see, so the observer's
        // capturing state is unknown and an Error here would be wrong.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private static void BeginCapture(EventObserver<NavigationEventArgs> target)
                    {
                        target.StartCapturingTasks();
                    }

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        BeginCapture(observer);
                        await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterLambdaStartsCapturing_NoDiagnostic()
    {
        // A nested function runs when its delegate is invoked, not where it is written, so a
        // StartCapturingTasks inside one puts the session beyond what a textual walk can place.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        Action begin = () => observer.StartCapturingTasks();
                        begin();
                        await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterObserverStoredInAField_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private EventObserver<NavigationEventArgs>? shared;

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        this.shared = observer;
                        await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterObserverPlacedInACollection_NoDiagnostic()
    {
        // A collection expression element and a collection initializer both hand the observer to code
        // that may open a session on it.
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> first = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        EventObserver<NavigationEventArgs> second = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        EventObserver<NavigationEventArgs>[] pooled = [first];
                        List<EventObserver<NavigationEventArgs>> listed = new List<EventObserver<NavigationEventArgs>> { second };
                        await first.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5));
                        await second.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterObserverAliasedToAnotherLocal_NoDiagnostic()
    {
        // The alias may have a session opened on it under its own name, so neither name is tracked.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        EventObserver<NavigationEventArgs> alias = observer;
                        alias.StartCapturingTasks();
                        await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterObserverYielded_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public IEnumerable<EventObserver<NavigationEventArgs>> TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        yield return observer;
                        _ = observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterObserverReturned_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public EventObserver<NavigationEventArgs> TestMethod(bool early)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        if (early)
                        {
                            return observer;
                        }

                        _ = observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5));
                        return observer;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitOnAnUnrelatedObserverStillReportsWhenAnotherEscapes_ReportsError()
    {
        // Treating an escape as method-wide would lose this genuine error. Only the escaping name stops
        // being tracked.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private static void BeginCapture(EventObserver<NavigationEventArgs> target)
                    {
                        target.StartCapturingTasks();
                    }

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> handedOut = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        EventObserver<NavigationEventArgs> kept = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        BeginCapture(handedOut);
                        await handedOut.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5));
                        await {|#0:kept.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksCompleteAsync", "kept");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that an observer obtained from something the walk cannot see into is not tracked, so a
    /// capture session the helper already opened is not reported as missing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task WaitForCapturedTasks_OnObserverFromHelper_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer = CreateCapturingObserver(driver);
                        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    private EventObserver<EntryAddedEventArgs> CreateCapturingObserver(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        observer.StartCapturingTasks();
                        return observer;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver020_CaptureSessionNotStartedAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer declared without an initializer at all is likewise not tracked.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task WaitForCapturedTasks_OnObserverDeclaredWithoutInitializer_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, bool flag)
                    {
                        EventObserver<EntryAddedEventArgs> observer;
                        observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        observer.StartCapturingTasks();
                        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver020_CaptureSessionNotStartedAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that declarations this rule has no business tracking are left alone: one whose
    /// initializer is not a call at all, and one initialized from a subscription call that is not
    /// AddObserver and so yields no observer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task WaitForCapturedTasks_WithAliasDeclaration_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        observer.StartCapturingTasks();
                        EventObserver<EntryAddedEventArgs> alias = observer;
                        EventDataCollector<EntryAddedEventArgs> collector = driver.Log.OnEntryAdded.AddDataCollector();
                        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                        collector.Dispose();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver020_CaptureSessionNotStartedAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WaitAfterTryWhoseRethrowingCatchStops_NoDiagnostic()
    {
        // A stop in a catch that rethrows is on a path that never reaches the wait, so the wait is not reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool abort)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        try
                        {
                            await Task.Delay(1);
                        }
                        catch (Exception) when (abort)
                        {
                            observer.StopCapturingTasks();
                            throw;
                        }

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterTryWhoseFinallyStops_ReportsError()
    {
        // A finally block runs on every way out of the try, so a stop there certainly ends the session before the wait.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool abort)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        try
                        {
                            await Task.Delay(1);
                        }
                        finally
                        {
                            observer.StopCapturingTasks();
                        }

                        await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task WaitInCatchAfterStartInTry_NoDiagnostic()
    {
        // A catch may begin after the start in the try has run, so a wait in the catch is not reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool abort)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        try
                        {
                            observer.StartCapturingTasks();
                            await Task.Delay(1);
                        }
                        catch (Exception)
                        {
                            await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitInCatchWithoutStart_ReportsError()
    {
        // No path through the try opens a session, so a wait in the catch certainly has none.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool abort)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        try
                        {
                            await Task.Delay(1);
                        }
                        catch (Exception)
                        {
                            await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task WaitInFinallyAfterStopInTry_NoDiagnostic()
    {
        // A finally may run after an exception thrown before the stop in the try, when the session is still open, so a wait there is not reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool abort)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        try
                        {
                            await Task.Delay(1);
                            observer.StopCapturingTasks();
                        }
                        finally
                        {
                            await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitInFinallyWithoutStart_ReportsError()
    {
        // No path into the finally has a session, so a wait there is reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool abort)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        try
                        {
                            await Task.Delay(1);
                        }
                        finally
                        {
                            await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task WaitAfterForeachLoopThatStops_NoDiagnostic()
    {
        // The loop body may never run, so a stop inside it does not certainly end the session.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string[] urls)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        foreach (string url in urls)
                        {
                            observer.StopCapturingTasks();
                        }

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterForLoopThatStops_NoDiagnostic()
    {
        // A for loop body, like a foreach body, may never run.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int count)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        for (int i = 0; i < count; i++)
                        {
                            observer.StopCapturingTasks();
                        }

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterWhileLoopThatStops_NoDiagnostic()
    {
        // A while loop body, like a foreach body, may never run.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool abort)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        while (abort)
                        {
                            observer.StopCapturingTasks();
                        }

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitInsideLoopBodyWithoutStart_ReportsError()
    {
        // Inside the body, the state is the state at loop entry, so a wait with no session opened before it is reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string[] urls)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        foreach (string url in urls)
                        {
                            await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task WaitAfterDoWhileLoopThatStops_ReportsError()
    {
        // A do...while body runs at least once, so a stop inside it certainly ends the session.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool abort)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        do
                        {
                            observer.StopCapturingTasks();
                        }
                        while (abort);

                        await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task TopLevelProgram_SameNameUsedInsideLaterClass_StillReportsError()
    {
        // A top-level program's compilation unit holds the types the file declares as well as the
        // program's own statements. The escape scan is scoped to the global statements, so a same-named
        // identifier handed on inside a class declared later in the file is not the program's local
        // observer escaping, and does not stop the local being tracked.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            BiDiDriver driver = new();
            EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
            Task[] tasks = await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};

            public class Helper
            {
                public static void Store(object observer) => Keep(observer);

                private static void Keep(object value)
                {
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        RealAssemblyAnalyzerTest<BiDiDriver020_CaptureSessionNotStartedAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WaitAfterReassigningObserverFromAddObserver_ReportsError()
    {
        // The assignment binds the name to a freshly created observer, which has no session, so the wait on it
        // is reported even though the observer the name used to refer to had one.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        Task[] tasks = await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task WaitAfterReassigningObserverFromOtherCode_ReportsNothing()
    {
        // An observer that comes from anywhere other than AddObserver may already have a session, so the
        // rule, which reports only certain misuse, treats it as capturing.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer = CreateCapturingObserver(driver);
                        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }

                    private static EventObserver<NavigationEventArgs> CreateCapturingObserver(BiDiDriver driver)
                    {
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        return observer;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterCoalescingAssignment_ReportsNothing()
    {
        // A ??= assignment may leave the variable bound to the observer that has a session, so the wait after
        // it is not certainly a mistake.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        observer ??= driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task AssignmentToOtherVariable_DoesNotAffectSession()
    {
        // Only an assignment to the tracked observer variable itself replaces the observer.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        int count = 0;
                        observer.StartCapturingTasks();
                        count = 1;
                        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }
    /// <summary>
    /// Tests that a wait in a catch is not reported when the try started and then stopped a capture
    /// session: the catch may be entered between the two, with the session open.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task WaitInCatch_AfterTryThatStartsThenStopsCapturing_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        try
                        {
                            observer.StartCapturingTasks();
                            observer.StopCapturingTasks();
                        }
                        catch (WebDriverBiDiException)
                        {
                            await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(1));
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task Wait_InLoopAfterStartOnEarlierIteration_ReportsNothing()
    {
        // The wait can only run on an iteration after the one that started the session.
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(List<string> urls)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        bool first = true;
                        foreach (string url in urls)
                        {
                            if (!first)
                            {
                                await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                            }

                            observer.StartCapturingTasks();
                            first = false;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task Wait_RunOnEveryLoopIterationBeforeStart_ReportsError()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(List<string> urls)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        foreach (string url in urls)
                        {
                            await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                            observer.StartCapturingTasks();
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task Wait_OnSameNameForEachVariableAfterSiblingLocal_ReportsNothing()
    {
        // The loop variable reuses the name of an observer with no session in a sibling block, whose state does not
        // apply to it.
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(List<EventObserver<EntryAddedEventArgs>> observers)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        {
                            EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        }

                        foreach (EventObserver<EntryAddedEventArgs> observer in observers)
                        {
                            await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task Wait_OnSameNamePatternVariableAfterSiblingLocal_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(object candidate)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        {
                            EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        }

                        {
                            if (candidate is EventObserver<EntryAddedEventArgs> observer)
                            {
                                await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                            }
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task Wait_OnSameNameLocalDeclaredInsideBranchAfterSiblingLocal_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private static EventObserver<EntryAddedEventArgs> GetObserver() => throw new NotImplementedException();

                    public async Task TestMethod(bool flag)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        {
                            EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        }

                        if (flag)
                        {
                            EventObserver<EntryAddedEventArgs> observer = GetObserver();
                            await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitAfterObserverHandedOn_ReportsNothing()
    {
        // A consumer's extension method, a capture method taken as a method group, and a pattern alias may each start
        // the session out of sight.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, string[]? names)
                    {
                        EventObserver<NavigationEventArgs> extended = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        extended.BeginCapture();
                        await extended.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));

                        EventObserver<NavigationEventArgs> conditional = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        conditional?.BeginCapture();
                        await conditional!.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                        string? id = conditional?.Id;
                        string? firstName = names?[0];

                        EventObserver<NavigationEventArgs> grouped = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        Prepare(grouped.StartCapturingTasks);
                        await grouped.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));

                        EventObserver<NavigationEventArgs> aliased = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        if (aliased is EventObserver<NavigationEventArgs> alias)
                        {
                            alias.StartCapturingTasks();
                        }

                        await aliased.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }

                    private static void Prepare(Action action) => action();
                }

                public static class ObserverExtensions
                {
                    public static void BeginCapture<T>(this EventObserver<T> observer) where T : WebDriverBiDiEventArgs => observer.StartCapturingTasks();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task WaitInDoLoopOrUnbracedBranchingLoopBody_JudgedByIteration()
    {
        // A wait under a branch may first run on a later iteration, after an earlier one started the session, whether
        // the loop is a do loop or its body is itself an if statement. A wait every iteration makes is judged on the
        // first, and a do loop's body always runs.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, bool flag)
                    {
                        EventObserver<NavigationEventArgs> repeated = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        bool capturing = false;
                        do
                        {
                            if (capturing)
                            {
                                await repeated.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                            }

                            repeated.StartCapturingTasks();
                            capturing = true;
                        }
                        while (flag);

                        EventObserver<NavigationEventArgs> unbraced = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        bool started = false;
                        while (flag)
                            if (started)
                                await unbraced.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                            else
                            {
                                unbraced.StartCapturingTasks();
                                started = true;
                            }

                        EventObserver<NavigationEventArgs> every = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        do
                        {
                            await {|#0:every.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                            every.StartCapturingTasks();
                        }
                        while (flag);

                        EventObserver<NavigationEventArgs> stopped = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        stopped.StartCapturingTasks();
                        do
                        {
                            stopped.StopCapturingTasks();
                        }
                        while (flag);

                        await {|#1:stopped.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10))|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("WaitForCapturedTasksAsync", "every"),
            new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1).WithArguments("WaitForCapturedTasksAsync", "stopped"));
    }

    [Fact]
    public async Task WaitOnObserverFromConsumerAddObserverOverload_ReportsNothing()
    {
        // A consumer's AddObserver extension overload may hand back an observer whose session it has started.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { }, capture: true);
                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));
                    }
                }

                public static class ObservableEventExtensions
                {
                    public static EventObserver<T> AddObserver<T>(this ObservableEvent<T> observableEvent, Action<T> handler, bool capture)
                        where T : WebDriverBiDiEventArgs
                    {
                        EventObserver<T> observer = observableEvent.AddObserver(handler);
                        if (capture)
                        {
                            observer.StartCapturingTasks();
                        }

                        return observer;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task OtherObserverMethodsBetweenStartAndWait_ReportNothing()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        Task[] captured = observer.TakeCapturedTasks();
                        string text = observer.ToString();
                        await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(10));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task Wait_AfterLoopOrSwitchLeftByJump_ReportsNothing()
    {
        // A break leaves a loop or a switch with the state it is reached with, and a continue ends the iteration with it,
        // so the session may still be open after a stop that follows the jump.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task DoBreak(ObservableEvent<NavigationEventArgs> navigated, bool keep)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        do
                        {
                            if (keep)
                            {
                                break;
                            }

                            observer.StopCapturingTasks();
                        }
                        while (false);

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    public async Task DoContinue(ObservableEvent<NavigationEventArgs> navigated, bool keep)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        do
                        {
                            if (keep)
                            {
                                continue;
                            }

                            observer.StopCapturingTasks();
                        }
                        while (false);

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    public async Task SwitchBreak(ObservableEvent<NavigationEventArgs> navigated, int kind, bool keep)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        switch (kind)
                        {
                            case 1:
                                if (keep)
                                {
                                    break;
                                }

                                observer.StopCapturingTasks();
                                break;
                            default:
                                observer.StopCapturingTasks();
                                break;
                        }

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    public async Task WhileBreak(ObservableEvent<NavigationEventArgs> navigated, bool more, bool done)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        while (more)
                        {
                            observer.StartCapturingTasks();
                            if (done)
                            {
                                break;
                            }

                            observer.StopCapturingTasks();
                        }

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    public async Task Goto(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        goto start;
                    wait:
                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                        return;
                    start:
                        observer.StartCapturingTasks();
                        goto wait;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task Wait_AfterDoLoopLeftStoppedOnEveryWayOut_ReportsError()
    {
        // The loop is left through its break or its condition, and the session is closed on both.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(ObservableEvent<NavigationEventArgs> navigated, bool more, bool done)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        do
                        {
                            observer.StopCapturingTasks();
                            if (done)
                            {
                                break;
                            }
                        }
                        while (more);

                        await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task Wait_InNestedLoops_JudgedByTheIterationsOfEveryLoopAndReportedOnce()
    {
        // A loop inside a loop is walked again for each walk of the outer one. A wait in it is still reported once, and
        // still allows for a later iteration of any loop around it.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task NeverStarted(ObservableEvent<NavigationEventArgs> navigated, int count, bool flag)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        for (int i = 0; i < count; i++)
                        {
                            for (int j = 0; j < count; j++)
                            {
                                for (int k = 0; k < count; k++)
                                {
                                    if (flag)
                                    {
                                        await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                                    }
                                }
                            }
                        }
                    }

                    public async Task StartedByAnEarlierIterationOfTheOutermostLoop(ObservableEvent<NavigationEventArgs> navigated, int count, bool flag)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        for (int i = 0; i < count; i++)
                        {
                            for (int j = 0; j < count; j++)
                            {
                                for (int k = 0; k < count; k++)
                                {
                                    await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                                }
                            }

                            if (flag)
                            {
                                observer.StartCapturingTasks();
                            }
                        }
                    }

                    public async Task StoppedByEveryIterationOfTheInnermostLoop(ObservableEvent<NavigationEventArgs> navigated, int count, bool flag)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        foreach (int outer in new int[count])
                        {
                            foreach (int middle in new int[count])
                            {
                                do
                                {
                                    if (flag)
                                    {
                                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                                    }

                                    observer.StopCapturingTasks();
                                    await {|#1:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                                }
                                while (flag);
                            }
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("WaitForCapturedTasksAsync", "observer"),
            new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1).WithArguments("WaitForCapturedTasksAsync", "observer"));
    }

    [Fact]
    public async Task Wait_AfterStartThroughWrappedReceiver_ReportsNothing()
    {
        // observer!, (observer) and observer?. name the observer exactly as the bare identifier does, in the member and in
        // a nested function.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task NullForgiving(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer!.StartCapturingTasks();
                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    public async Task Parenthesized(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        (observer).StartCapturingTasks();
                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    public async Task NullConditional(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs>? observer = navigated.AddObserver(args => { });
                        observer?.StartCapturingTasks();
                        await observer!.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    public async Task InNestedFunction(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        Action start = () => observer!.StartCapturingTasks();
                        start();
                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task Wait_ThroughWrappedReceiverWithoutStart_ReportsError()
    {
        // A wait through a wrapped receiver is a wait on the observer, and a comparison or a pattern that declares no
        // variable does not hand the observer on.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        if (observer == null || observer is null)
                        {
                            return;
                        }

                        await {|#0:observer!.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("WaitForCapturedTasksAsync", "observer"));
    }

    [Fact]
    public async Task Wait_OnObserverGivenAnotherNameOrOnFieldSharingItsName_ReportsNothing()
    {
        // An observer given another name may have a session opened through it, and a field that shares the name of a local
        // whose scope has ended is not that local.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private EventObserver<NavigationEventArgs> observer = null!;

                    public async Task CoalesceAlias(ObservableEvent<NavigationEventArgs> navigated, EventObserver<NavigationEventArgs>? cached)
                    {
                        EventObserver<NavigationEventArgs> created = navigated.AddObserver(args => { });
                        EventObserver<NavigationEventArgs> active = cached ?? created;
                        active.StartCapturingTasks();
                        await created.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    public async Task LambdaReturn(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> created = navigated.AddObserver(args => { });
                        Func<EventObserver<NavigationEventArgs>> get = () => created;
                        get().StartCapturingTasks();
                        await created.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    public async Task FieldAfterLocal(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        {
                            EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        }

                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task Wait_AfterLoopLeftByBreakThroughFinallyThatStops_ReportsError()
    {
        // A break or a continue that leaves a try statement runs its finally block on the way, so what the block does
        // holds where the jump lands.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(ObservableEvent<NavigationEventArgs> navigated, bool more, bool done)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        do
                        {
                            try
                            {
                                if (done)
                                {
                                    break;
                                }
                            }
                            finally
                            {
                                observer.StopCapturingTasks();
                            }
                        }
                        while (more);

                        await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task Wait_OnObserverReboundInsideNestedFunction_ReportsNothing()
    {
        // A nested function runs when its delegate is invoked, so an observer it rebinds may be one with a session open by
        // the time of the wait.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        Action swap = () => observer = CreateStarted(navigated);
                        swap();
                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }

                    private static EventObserver<NavigationEventArgs> CreateStarted(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> started = navigated.AddObserver(args => { });
                        started.StartCapturingTasks();
                        return started;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    [Fact]
    public async Task Wait_OnObserverWhenNestedFunctionAssignsSomethingElse_ReportsError()
    {
        // An assignment inside a nested function stops the tracking of the variable it assigns to, not of the observer.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        int count = 0;
                        Action increment = () => count = count + 1;
                        increment();
                        await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that an observer replaced by one that may already be capturing is not reported, wherever the
    /// replacement is written.
    /// </summary>
    /// <param name="statements">The statements that replace the observer and wait on it.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("try { observer = GetCapturing(); await Task.Yield(); } catch (Exception) { await observer.WaitForCapturedTasksAsync(1, timeout); }")]
    [InlineData("try { observer = GetCapturing(); await Task.Yield(); } finally { await observer.WaitForCapturedTasksAsync(1, timeout); }")]
    [InlineData("(observer, count) = (GetCapturing(), 1); await observer.WaitForCapturedTasksAsync(1, timeout);")]
    [InlineData("switch (count) { case 0 when (observer = GetCapturing()) != null: await observer.WaitForCapturedTasksAsync(1, timeout); break; }")]
    public async Task Wait_OnObserverReplacedByOneThatMayBeCapturing_NoDiagnostic(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(ObservableEvent<NavigationEventArgs> navigated, TimeSpan timeout, int count)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        {{statements}}
                    }

                    private static EventObserver<NavigationEventArgs> GetCapturing() => null!;
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a variable a case pattern declares is not judged by the state of an earlier observer of the same name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Wait_OnCasePatternVariableNamedAsEarlierObserver_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(ObservableEvent<NavigationEventArgs> navigated, object candidate)
                    {
                        {
                            EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                            observer.Unobserve();
                        }

                        switch (candidate)
                        {
                            case EventObserver<NavigationEventArgs> observer:
                                await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                                break;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a session opened through one arm of a conditional receiver may be the observer's.
    /// </summary>
    /// <param name="receiver">The conditional receiver, with its member access operator.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("(useFirst ? first : other).")]
    [InlineData("(useFirst ? first : other)!.")]
    [InlineData("(useFirst ? other : (first))?.")]
    public async Task WaitAfterStartThroughConditionalReceiver_NoDiagnostic(string receiver)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(ObservableEvent<NavigationEventArgs> navigated, EventObserver<NavigationEventArgs> other, bool useFirst)
                    {
                        EventObserver<NavigationEventArgs> first = navigated.AddObserver(args => { });
                        {{receiver}}StartCapturingTasks();
                        await first.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that handing a variable to other code does not hide a mistake made with another variable of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Observer_WhenEarlierVariableOfSameNameIsHandedOn_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        {
                            EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => { });
                            await UseAsync(observer);
                        }

                        {
                            EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => { });
                            await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(1))|};
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a nested function using a variable does not hide a mistake made with another variable of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Observer_WhenVariableOfSameNameIsStartedInNestedFunction_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        {
                            EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => { });
                            EventHandler handler = (sender, args) => observer.StartCapturingTasks();
                            handler(null, EventArgs.Empty);
                        }

                        {
                            EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => { });
                            await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(1))|};
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that an observer assigned from a consumer's method named AddObserver, which may have opened a session,
    /// is not taken for a new one.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task WaitOnObserverFromOwnAddObserverMethod_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class Page
                {
                    private readonly BiDiDriver driver = new();

                    public EventObserver<EntryAddedEventArgs> AddObserver()
                    {
                        EventObserver<EntryAddedEventArgs> observer = this.driver.Log.OnEntryAdded.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        return observer;
                    }
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, Page page)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => { });
                        observer = page.AddObserver();
                        await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(1));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that an observer AddObserver returns is new, however the call is wrapped.
    /// </summary>
    /// <param name="declaration">The declaration under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("EventObserver<EntryAddedEventArgs> observer = (driver.Log.OnEntryAdded.AddObserver(args => { }))!;")]
    [InlineData("EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => { }); observer.StartCapturingTasks(); observer = (driver.Log.OnEntryAdded.AddObserver(args => { }))!;")]
    public async Task WaitOnObserverFromWrappedAddObserver_ReportsError(string declaration)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        {{declaration}}
                        await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(1))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a nested function that calls a method that neither starts nor stops a session does not keep a wait
    /// from being reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NestedFunctionThatOnlyReadsTheObserver_DoesNotStopTracking()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task Run(BiDiDriver driver)
                {
                    EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                    Action release = () => observer.Unobserve();
                    await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(1))|};
                    release();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(testCode, expected);
    }

    [Theory]
    [InlineData("holder.Callback!();")]
    [InlineData("(holder.Callback!)();")]
    [InlineData("holder.GetModule<Action>()();")]
    [InlineData("holder.Callback!.Invoke();")]
    public async Task DelegateCalledThroughWrappedMember_StillReports(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        Holder holder = new();
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        {{statements}}
                        await {|#0:observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(1))|};
                    }

                    public class Holder
                    {
                        public Action Callback { get; set; }

                        public T GetModule<T>() => default;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("WaitForCapturedTasksAsync", "observer"));
    }
}
