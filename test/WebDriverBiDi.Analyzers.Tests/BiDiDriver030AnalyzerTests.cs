// <copyright file="BiDiDriver030AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver030 analyzer.
/// </summary>
public class BiDiDriver030AnalyzerTests
{
    [Fact]
    public async Task SecondStartCapturingTasks_ReportsWarning()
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
                    public void TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        {|#0:observer.StartCapturingTasks()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAfterStopCapturingTasks_ReportsNothing()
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
                    public void TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        observer.StopCapturingTasks();
                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAfterWaitForCapturedTasks_ReportsNothing()
    {
        // A wait that collects its full batch ends the session itself, so a start after one is not a
        // duplicate.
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
                        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                        observer.StartCapturingTasks();
                        bool complete = await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5));
                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task SingleStartCapturingTasks_ReportsNothing()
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
                    public void TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        observer.Unobserve();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartInOneBranchOnly_ReportsNothing()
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
                    public void TestMethod(bool capture)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        if (capture)
                        {
                            observer.StartCapturingTasks();
                        }

                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StopInOneBranchOnly_ReportsNothing()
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
                    public void TestMethod(bool release)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        if (release)
                        {
                            observer.StopCapturingTasks();
                        }

                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartInSwitchSectionWithNoPriorSession_ReportsNothing()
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
                    public void TestMethod(int mode)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        switch (mode)
                        {
                            case 1:
                                observer.StartCapturingTasks();
                                break;
                        }

                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartInBothBranches_ReportsWarning()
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
                    public void TestMethod(bool capture)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        if (capture)
                        {
                            observer.StartCapturingTasks();
                        }
                        else
                        {
                            observer.StartCapturingTasks();
                        }

                        {|#0:observer.StartCapturingTasks()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task ReadInsideConditionOfIf_EndsTheSessionForBothBranches()
    {
        // A call in the condition executes unconditionally, before either branch and before anything
        // that follows the if. The read there ends the session, so neither later start is a duplicate.
        // Were the condition not walked, the start after the if would be reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool flag)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        if (await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(5)))
                        {
                            observer.StartCapturingTasks();
                            observer.StopCapturingTasks();
                        }

                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartInEverySwitchSection_ReportsWarning()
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
                    public void TestMethod(int mode)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        switch (mode)
                        {
                            case 1:
                                observer.StopCapturingTasks();
                                observer.StartCapturingTasks();
                                break;
                            default:
                                observer.StopCapturingTasks();
                                observer.StartCapturingTasks();
                                break;
                        }

                        {|#0:observer.StartCapturingTasks()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StopInOneSwitchSection_ReportsNothing()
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
                    public void TestMethod(int mode)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        switch (mode)
                        {
                            case 1:
                                observer.StopCapturingTasks();
                                break;
                        }

                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartInsideNestedFunction_ReportsNothing()
    {
        // A lambda body runs when the delegate is invoked, not at its textual position, so a start there
        // is not judged against the state at that point.
        string testCode = """
            using System;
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
                        observer.StartCapturingTasks();
                        Action restart = () => observer.StartCapturingTasks();
                        restart();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartOnUntrackedReceivers_ReportsNothing()
    {
        // A parameter-supplied observer is not tracked, a non-observer local is not tracked, and a call
        // whose receiver is not a plain identifier is not matched.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class Holder
                {
                    public EventObserver<NavigationEventArgs> Observer { get; set; } = null!;
                }

                public class TestClass
                {
                    public void TestMethod(EventObserver<NavigationEventArgs> parameterObserver, Holder holder)
                    {
                        int counter = 0;
                        counter++;
                        parameterObserver.StartCapturingTasks();
                        parameterObserver.StartCapturingTasks();
                        holder.Observer.StartCapturingTasks();
                        holder.Observer.StartCapturingTasks();
                        Console.WriteLine(counter);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task DuplicateStartInTopLevelProgram_ReportsWarning()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            BiDiDriver driver = new();
            EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
            observer.StartCapturingTasks();
            {|#0:observer.StartCapturingTasks()|};
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        RealAssemblyAnalyzerTest<BiDiDriver030_DuplicateCaptureSessionAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task StartAfterObserverPassedToHelper_NoDiagnostic()
    {
        // The helper may end the session, which this rule cannot see, so the second start is not known
        // to be a duplicate.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private static void Release(EventObserver<NavigationEventArgs> target)
                    {
                        target.StopCapturingTasks();
                    }

                    public void TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        Release(observer);
                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAfterLambdaStopsCapturing_NoDiagnostic()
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
                    public void TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        Action release = () => observer.StopCapturingTasks();
                        release();
                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartOnAKeptObserver_StillReportsWhenAnotherEscapes()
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
                    private static void Release(EventObserver<NavigationEventArgs> target)
                    {
                        target.StopCapturingTasks();
                    }

                    public void TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> handedOut = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        EventObserver<NavigationEventArgs> kept = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        handedOut.StartCapturingTasks();
                        Release(handedOut);
                        handedOut.StartCapturingTasks();
                        kept.StartCapturingTasks();
                        {|#0:kept.StartCapturingTasks()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("kept");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAfterObserverEscapesThroughCast_ReportsNothing()
    {
        // The observer is handed to other code through a cast, which may open or close a session
        // this rule cannot see, so the observer is not tracked and neither start is reported.
        string testCode = """
            using System;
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
                        Keep((IDisposable)observer);
                        observer.StartCapturingTasks();
                        observer.StartCapturingTasks();
                    }

                    private static void Keep(IDisposable disposable) { }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAfterStartInsideForLoop_ReportsNothing()
    {
        // A for loop's body may run zero times, so a session opened inside it is not certainly active
        // for the start that follows the loop. The declaration, condition and incrementor are walked
        // too, so a start placed in any of them is judged in its own position.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(int count)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        for (int i = 0; i < count; i++)
                        {
                            observer.StartCapturingTasks();
                            break;
                        }

                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAfterStartInsideWhileLoop_ReportsNothing()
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
                    public void TestMethod(bool flag)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        while (flag)
                        {
                            observer.StartCapturingTasks();
                            break;
                        }

                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task SecondStartInsideLoopBody_ReportsWarning()
    {
        // Inside the body the session opened earlier in the same body is certainly active, so a second
        // start there is still reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(string[] urls)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        foreach (string url in urls)
                        {
                            observer.StartCapturingTasks();
                            {|#0:observer.StartCapturingTasks()|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAfterLoopWithSessionOpenedBeforeIt_ReportsWarning()
    {
        // A session opened before the loop is certainly active afterwards whether or not the body runs.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(string[] urls)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        foreach (string url in urls)
                        {
                            Console.WriteLine(url);
                        }

                        {|#0:observer.StartCapturingTasks()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAfterTryThatStarts_ReportsWarning()
    {
        // The try block completing is the only way to reach the second start, and it leaves a session active.
        // The empty finally does not change that.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool retry)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        try
                        {
                            observer.StartCapturingTasks();
                            await Task.Delay(1);
                        }
                        finally
                        {
                        }

                        {|#0:observer.StartCapturingTasks()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAfterTryWhoseCatchDoesNotStart_ReportsNothing()
    {
        // A catch that completes without a session is another way out of the try, so the second start is not certain to be a duplicate.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool retry)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        try
                        {
                            observer.StartCapturingTasks();
                            await Task.Delay(1);
                        }
                        catch (Exception) when (retry)
                        {
                        }

                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartInCatchWhenStartedBeforeTry_ReportsWarning()
    {
        // A session opened before the try, with nothing in the try ending it, is certainly active in the catch.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool retry)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        try
                        {
                            await Task.Delay(1);
                        }
                        catch (Exception)
                        {
                            {|#0:observer.StartCapturingTasks()|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartInCatchAfterStartInTry_ReportsNothing()
    {
        // A catch may begin before the start in the try has run, so a start in the catch is not certain to be a duplicate.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool retry)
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
                            observer.StartCapturingTasks();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAfterTryWhoseFinallyStarts_ReportsWarning()
    {
        // A finally runs on every way out of the try, so a start there certainly leaves a session active.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool retry)
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        try
                        {
                            await Task.Delay(1);
                        }
                        finally
                        {
                            observer.StartCapturingTasks();
                        }

                        {|#0:observer.StartCapturingTasks()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAfterTryWhoseFinallyStops_ReportsNothing()
    {
        // A stop in a finally certainly ends the session opened before the try.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool retry)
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

                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartInFinallyAfterStartInTry_ReportsNothing()
    {
        // The finally may run after an exception thrown before the start in the try, when no session is
        // active, so a start in the finally is not certain to be a duplicate.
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
                        try
                        {
                            await Task.Delay(1);
                            observer.StartCapturingTasks();
                        }
                        finally
                        {
                            observer.StartCapturingTasks();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAfterReassigningObserver_ReportsNothing()
    {
        // The assignment binds the name to a different observer, which has no session of its own, so the
        // start after it is not a duplicate; before this case was handled the rule reported it.
        string testCode = """
            using System;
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
                        observer.StartCapturingTasks();
                        observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task AssignmentToField_DoesNotResetSession()
    {
        // An assignment whose target is not a plain name cannot rebind the observer variable.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private int count;

                    public void TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        this.count = 1;
                        {|#0:observer.StartCapturingTasks()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task AssignmentToOtherVariable_DoesNotResetSession()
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
                    public void TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        int count = 0;
                        observer.StartCapturingTasks();
                        count = 1;
                        {|#0:observer.StartCapturingTasks()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }
    /// <summary>
    /// Tests that a start in a catch is not reported when the try stopped and restarted the session:
    /// the catch may be entered after the stop, with no session open.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StartInCatch_AfterTryThatStopsThenStartsCapturing_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        observer.StartCapturingTasks();
                        try
                        {
                            observer.StopCapturingTasks();
                            observer.StartCapturingTasks();
                        }
                        catch (WebDriverBiDiException)
                        {
                            observer.StartCapturingTasks();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a start in a catch is not reported when the try rebinds the observer: the catch may
    /// be entered after the assignment, when the name holds an observer with no session.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StartInCatch_AfterTryThatRebindsTheObserver_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        observer.StartCapturingTasks();
                        try
                        {
                            observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        }
                        catch (WebDriverBiDiException)
                        {
                            observer.StartCapturingTasks();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartCapturingTasks_OnSameNameForEachVariableAfterCapturingSiblingLocal_ReportsNothing()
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
                    public async Task TestMethod(List<EventObserver<EntryAddedEventArgs>> observers)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        {
                            EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                            observer.StartCapturingTasks();
                        }

                        foreach (EventObserver<EntryAddedEventArgs> observer in observers)
                        {
                            observer.StartCapturingTasks();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartCapturingTasks_OnSameNamePatternVariableAfterCapturingSiblingLocal_ReportsNothing()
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
                            observer.StartCapturingTasks();
                        }

                        {
                            if (candidate is EventObserver<EntryAddedEventArgs> observer)
                            {
                                observer.StartCapturingTasks();
                            }
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAfterCallThatMayHaveEndedSession_ReportsNothing()
    {
        // A wait in the try may end the session before its exception reaches the catch; a wrapped stop, a wait inside a
        // local function, and a disposal all end it.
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
                        EventObserver<NavigationEventArgs> waited = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        waited.StartCapturingTasks();
                        try
                        {
                            await waited.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                        }
                        catch (Exception)
                        {
                            waited.StartCapturingTasks();
                        }

                        EventObserver<NavigationEventArgs> forgiven = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        forgiven.StartCapturingTasks();
                        forgiven!.StopCapturingTasks();
                        forgiven.StartCapturingTasks();

                        EventObserver<NavigationEventArgs> conditional = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        conditional.StartCapturingTasks();
                        conditional?.StopCapturingTasks();
                        conditional.StartCapturingTasks();

                        EventObserver<NavigationEventArgs> nested = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        nested.StartCapturingTasks();
                        async Task WaitAsync() => await nested.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(5));
                        await WaitAsync();
                        nested.StartCapturingTasks();

                        EventObserver<NavigationEventArgs> disposed = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        disposed.StartCapturingTasks();
                        disposed.Dispose();
                        disposed.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartOnVariableSharingNameOfEarlierLocal_ReportsNothing()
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
                    private EventObserver<NavigationEventArgs>? observer;

                    public void TestMethod(BiDiDriver driver, object candidate, ObserverHolder holder)
                    {
                        holder.Observer!.StartCapturingTasks();
                        this.observer?.StopCapturingTasks();

                        {
                            EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                            observer.StartCapturingTasks();
                        }

                        observer!.StartCapturingTasks();

                        {
                            EventObserver<NavigationEventArgs> other = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                            other.StartCapturingTasks();
                        }

                        switch (candidate)
                        {
                            case EventObserver<NavigationEventArgs> other:
                                other.StartCapturingTasks();
                                break;
                        }

                        EventObserver<NavigationEventArgs> first = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        EventObserver<NavigationEventArgs> second = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        first.StartCapturingTasks();
                        (first, second) = (second, first);
                        first.StartCapturingTasks();
                    }
                }

                public class ObserverHolder
                {
                    public EventObserver<NavigationEventArgs>? Observer { get; set; }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartAfterLoopOrSwitchLeftByJumpBeforeStart_ReportsNothing()
    {
        // A break leaves a loop or a switch with the state it is reached with, and a continue ends the iteration with it,
        // so the start that follows the jump has not certainly run.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void DoBreak(ObservableEvent<NavigationEventArgs> navigated, bool skip)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        do
                        {
                            if (skip)
                            {
                                break;
                            }

                            observer.StartCapturingTasks();
                        }
                        while (false);

                        observer.StartCapturingTasks();
                    }

                    public void DoContinue(ObservableEvent<NavigationEventArgs> navigated, bool skip)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        do
                        {
                            if (skip)
                            {
                                continue;
                            }

                            observer.StartCapturingTasks();
                        }
                        while (false);

                        observer.StartCapturingTasks();
                    }

                    public void SwitchBreak(ObservableEvent<NavigationEventArgs> navigated, int kind, bool skip)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        switch (kind)
                        {
                            case 1:
                                if (skip)
                                {
                                    break;
                                }

                                observer.StartCapturingTasks();
                                break;
                            default:
                                observer.StartCapturingTasks();
                                break;
                        }

                        observer.StartCapturingTasks();
                    }

                    public void WhileBreak(ObservableEvent<NavigationEventArgs> navigated, bool more, bool done)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        while (more)
                        {
                            observer.StopCapturingTasks();
                            if (done)
                            {
                                break;
                            }

                            observer.StartCapturingTasks();
                        }

                        observer.StartCapturingTasks();
                    }

                    public void Goto(ObservableEvent<NavigationEventArgs> navigated, bool skip)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        if (skip)
                        {
                            goto start;
                        }

                        observer.StartCapturingTasks();
                        return;
                    start:
                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartInOrAfterDoLoopWithSessionCertainlyOpen_ReportsWarning()
    {
        // A do…while body runs at least once, so a session opened before it is open in it, and one the body opens on every
        // way out is open after it.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(ObservableEvent<NavigationEventArgs> navigated, bool more, bool done)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        do
                        {
                            {|#0:observer.StartCapturingTasks()|};
                            observer.StopCapturingTasks();
                        }
                        while (more);

                        do
                        {
                            observer.StartCapturingTasks();
                            if (done)
                            {
                                break;
                            }
                        }
                        while (more);

                        {|#1:observer.StartCapturingTasks()|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("observer"),
            new DiagnosticResult(BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(1).WithArguments("observer"));
    }

    [Fact]
    public async Task StartAfterStopThroughWrappedReceiverInNestedFunctionOrThroughAnotherName_ReportsNothing()
    {
        // A nested function that stops the session through a wrapped receiver may run between the starts, and what is done
        // through either name of an observer happens to both.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void StoppedInNestedFunction(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        Action stop = () => observer!.StopCapturingTasks();
                        observer.StartCapturingTasks();
                        stop();
                        observer.StartCapturingTasks();
                    }

                    public void StoppedThroughOtherName(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        EventObserver<NavigationEventArgs> active = observer;
                        active.StartCapturingTasks();
                        observer.StopCapturingTasks();
                        active.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartUnderBranchInLoopThatStopsTheSession_ReportsNothing()
    {
        // A start under a branch in a loop body may first run on a later iteration, which an earlier one entered with the
        // session closed.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void ForLoop(ObservableEvent<NavigationEventArgs> navigated, int count)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        for (int i = 0; i < count; i++)
                        {
                            if (i > 0)
                            {
                                observer.StartCapturingTasks();
                            }

                            observer.StopCapturingTasks();
                        }
                    }

                    public void NestedLoops(ObservableEvent<NavigationEventArgs> navigated, int count, bool flag)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        for (int i = 0; i < count; i++)
                        {
                            for (int j = 0; j < count; j++)
                            {
                                for (int k = 0; k < count; k++)
                                {
                                    if (flag)
                                    {
                                        observer.StartCapturingTasks();
                                    }
                                }
                            }

                            if (flag)
                            {
                                continue;
                            }

                            observer.StopCapturingTasks();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    [Fact]
    public async Task StartInLoopsWithSessionOpenOnEveryIteration_ReportsWarningOnce()
    {
        // A start that every iteration makes runs on the first, with the session open, and one under a branch in nested
        // loops that never close the session finds it open on every iteration of each. Each is reported once, however many
        // times the loops are walked.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void EveryIteration(ObservableEvent<NavigationEventArgs> navigated, int count)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        for (int i = 0; i < count; i++)
                        {
                            {|#0:observer.StartCapturingTasks()|};
                            observer.StopCapturingTasks();
                        }
                    }

                    public void NestedLoops(ObservableEvent<NavigationEventArgs> navigated, int count, bool flag)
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
                                        {|#1:observer.StartCapturingTasks()|};
                                    }
                                }
                                while (flag);
                            }
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("observer"),
            new DiagnosticResult(BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(1).WithArguments("observer"));
    }

    [Fact]
    public async Task StartAfterLoopLeftByBreakThroughFinallyThatStarts_ReportsWarning()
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
                    public void TestMethod(ObservableEvent<NavigationEventArgs> navigated, bool more, bool done)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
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
                                observer.StartCapturingTasks();
                            }
                        }
                        while (more);

                        {|#0:observer.StartCapturingTasks()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAfterStartOnObserverReboundInsideNestedFunction_ReportsNothing()
    {
        // A nested function runs when its delegate is invoked, so an observer it rebinds may be a new one, with no
        // session, by the time of the second start.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(ObservableEvent<NavigationEventArgs> navigated)
                    {
                        EventObserver<NavigationEventArgs> observer = navigated.AddObserver(args => { });
                        Action swap = () => observer = navigated.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        swap();
                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a session closed through one arm of a conditional receiver may be the observer's.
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
                        first.StartCapturingTasks();
                        {{receiver}}StopCapturingTasks();
                        first.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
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
                            observer.StartCapturingTasks();
                            {|#0:observer.StartCapturingTasks()|};
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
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
                            observer.StartCapturingTasks();
                            {|#0:observer.StartCapturingTasks()|};
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that the end of a <c>using</c> statement over an observer ends its session, and that its body, and one
    /// over anything else, do not.
    /// </summary>
    /// <param name="statements">The statements, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("using (observer) { observer.StartCapturingTasks(); } observer.StartCapturingTasks();")]
    [InlineData("observer.StartCapturingTasks(); await using (observer) { } observer.StartCapturingTasks();")]
    [InlineData("observer.StartCapturingTasks(); await using (observer.ConfigureAwait(false)) { } observer.StartCapturingTasks();")]
    [InlineData("observer.StartCapturingTasks(); try { using (observer) { } } catch (Exception) { observer.StartCapturingTasks(); }")]
    [InlineData("while (flag) { using (observer) { observer.StartCapturingTasks(); if (flag) { break; } } break; } observer.StartCapturingTasks();")]
    [InlineData("observer.StartCapturingTasks(); using (observer) { observer = other; } observer.StartCapturingTasks();")]
    [InlineData("using (observer) { observer.StartCapturingTasks(); {|#0:observer.StartCapturingTasks()|}; }")]
    [InlineData("using (System.IO.MemoryStream stream = new()) { observer.StartCapturingTasks(); } {|#0:observer.StartCapturingTasks()|};")]
    [InlineData("observer.StartCapturingTasks(); using (resource) { } {|#0:observer.StartCapturingTasks()|};")]
    [InlineData("observer.StartCapturingTasks(); try { using (resource) { } } catch (Exception) { {|#0:observer.StartCapturingTasks()|}; }")]
    public async Task StartAroundUsingStatement_ReportedOnlyWhileTheSessionIsActive(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver, EventObserver<EntryAddedEventArgs> other, IDisposable resource, bool flag)
                {
                    EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => { });
                    {{statements}}
                    await Task.CompletedTask;
                }
            }
            """;

        DiagnosticResult[] expected = statements.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("observer")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode, expected);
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
                        observer.StartCapturingTasks();
                        {|#0:observer.StartCapturingTasks()|};
                    }

                    public class Holder
                    {
                        public Action Callback { get; set; }

                        public T GetModule<T>() => default;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("observer"));
    }

    [Theory]
    [InlineData("for (int i = 0; i < 2; observer = driver.Log.OnEntryAdded.AddObserver(e => { }), i++) { if (i == 0) { continue; } observer.StartCapturingTasks(); }")]
    public async Task StartSkippedByContinueUntilObserverIsReplaced_ReportsNothing(string statements)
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
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        observer.StartCapturingTasks();
                        {{statements}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(testCode);
    }
}
