// <copyright file="BiDiDriver029AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver029 analyzer.
/// </summary>
public class BiDiDriver029AnalyzerTests
{
    /// <summary>
    /// A custom driver, module and result used by the tests that exercise the module-command path and
    /// the disposal of a driver's own member. A user cannot add a property to <c>BiDiDriver</c>, so a
    /// derived driver is the only way a module other than the fifteen built-in ones is reached as
    /// <c>driver.Something.Method()</c>.
    /// </summary>
    private const string CustomDriverDeclarations = """

        namespace TestApp
        {
            public record CustomResult : CommandResult
            {
            }

            public class CustomModule : Module
            {
                public CustomModule(IBiDiModuleHost driver) : base(driver) { }

                public override string ModuleName => "custom";

                public void DoWork() { }

                public Task<int> ComputeAsync() => Task.FromResult(0);

                public Task<CustomResult> SendAsync() => Task.FromResult(new CustomResult());
            }

            public class OwnedResource : IAsyncDisposable
            {
                public ValueTask DisposeAsync() => default;
            }

            public class CustomDriver : BiDiDriver
            {
                public CustomDriver()
                {
                    this.Custom = new CustomModule(this);
                }

                public CustomModule Custom { get; }

                public OwnedResource Resource { get; } = new();
            }
        }
        """;

    [Fact]
    public async Task RegisterEventPrefixAfterDispose_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.DisposeAsync();
                        {|#0:driver.RegisterEventPrefix<string>("test.", info => Task.CompletedTask)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("RegisterEventPrefix", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task ModuleCommandAfterDispose_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        await {|#0:driver.Session.StatusAsync()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task DisposalGuardedDriverMembersAfterDispose_ReportError()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        await {|#0:driver.StartAsync(url)|};
                        await {|#1:driver.ExecuteCommandAsync<StatusCommandResult>(new StatusCommandParameters())|};
                        {|#2:driver.RegisterEvent<string>("custom.event", info => Task.CompletedTask)|};
                        SessionModule module = {|#3:driver.GetModule<SessionModule>("session")|};
                        {|#4:driver.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver())|};
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver029_DriverUseAfterDisposalAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.AddRange(
        [
            CreateExpected(0, "StartAsync"),
            CreateExpected(1, "ExecuteCommandAsync"),
            CreateExpected(2, "RegisterEvent"),
            CreateExpected(3, "GetModule"),
            CreateExpected(4, "RegisterTypeInfoResolver"),
        ]);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task StopAsyncAndSecondDisposeAfterDispose_ReportNothing()
    {
        // StopAsync finds the transport already disconnected and returns, and DisposeAsync is idempotent;
        // neither throws on a disposed driver.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        await driver.StopAsync();
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task ObservingEventAfterDispose_ReportsNothing()
    {
        // Reaching an observable event through a module property touches no disposal guard.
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
                        await driver.DisposeAsync();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.Unobserve();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task CommandBeforeDispose_ReportsNothing()
    {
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
                        BiDiDriver driver = new();
                        await driver.StartAsync(url);
                        await driver.Session.StatusAsync();
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task ReassignedAfterDispose_ReportsNothing()
    {
        // Rebinding the variable makes it name a different driver, so the disposal no longer applies.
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
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        driver = new BiDiDriver();
                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UnrelatedAssignments_ReportNothing()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private int count;

                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new();
                        int local = 0;
                        this.count = 1;
                        local = 2;
                        Console.WriteLine(local);
                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeInOneBranchOnly_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool shouldDispose)
                    {
                        BiDiDriver driver = new();
                        if (shouldDispose)
                        {
                            await driver.DisposeAsync();
                        }

                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeInBothBranches_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool flag)
                    {
                        BiDiDriver driver = new();
                        if (flag)
                        {
                            await driver.DisposeAsync();
                        }
                        else
                        {
                            await driver.DisposeAsync();
                        }

                        await {|#0:driver.StartAsync(url)|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "StartAsync"));
    }

    [Fact]
    public async Task UseInsideBranchAfterDisposeInCondition_ReportsError()
    {
        // A call in the condition executes unconditionally, before either branch.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public bool Release(BiDiDriver driver)
                    {
                        return true;
                    }

                    public async Task TestMethod(string url, BiDiDriver other)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        if (this.Release(other))
                        {
                            await {|#0:driver.StartAsync(url)|};
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "StartAsync"));
    }

    [Fact]
    public async Task DisposeInEverySwitchSection_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, int mode)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        switch (mode)
                        {
                            case 1:
                                Console.WriteLine("one");
                                break;
                            default:
                                Console.WriteLine("other");
                                break;
                        }

                        await {|#0:driver.StartAsync(url)|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "StartAsync"));
    }

    [Fact]
    public async Task DisposeInOneSwitchSectionOnly_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, int mode)
                    {
                        BiDiDriver driver = new();
                        switch (mode)
                        {
                            case 1:
                                await driver.DisposeAsync();
                                break;
                        }

                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeInTryUseInCatch_ReportsNothing()
    {
        // A catch clause may begin after any prefix of the try block, so the dispose may not have run.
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
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync(url);
                            await driver.DisposeAsync();
                        }
                        catch (InvalidOperationException ex) when (ex.Message.Length > 0)
                        {
                            await driver.Session.StatusAsync();
                        }
                        catch (Exception)
                        {
                            await driver.Session.StatusAsync();
                        }
                        finally
                        {
                            await driver.StopAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeBeforeTryUseInCatchAndFinally_ReportsError()
    {
        // Disposed on entry and never rebound in the try, so every partial execution leaves it disposed.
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
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        try
                        {
                            Console.WriteLine("work");
                        }
                        catch (Exception)
                        {
                            await {|#0:driver.StartAsync(url)|};
                        }
                        finally
                        {
                            await {|#1:driver.Session.StatusAsync()|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult[] expected = [CreateExpected(0, "StartAsync"), CreateExpected(1, "StatusAsync")];
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task UseAfterTryThatDisposesOnEveryPath_ReportsError()
    {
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
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.DisposeAsync();
                        }
                        catch (Exception)
                        {
                            await driver.DisposeAsync();
                        }

                        await {|#0:driver.StartAsync(url)|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "StartAsync"));
    }

    [Fact]
    public async Task UseAfterTryThatDisposesOnlyInTryBlock_ReportsNothing()
    {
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
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.DisposeAsync();
                        }
                        catch (Exception)
                        {
                            Console.WriteLine("failed");
                        }

                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UseAfterUsingStatementOverExistingDriver_ReportsError()
    {
        // The using statement disposes the driver when its body finishes.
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
                        BiDiDriver driver = new();
                        await using (driver)
                        {
                            await driver.StartAsync(url);
                        }

                        await {|#0:driver.Session.StatusAsync()|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "StatusAsync"));
    }

    [Fact]
    public async Task UsingStatementDeclarationAndUnrelatedResource_ReportNothing()
    {
        // A using statement that declares its own driver disposes it at a point no later statement can
        // reach, and a using statement over an unrelated resource leaves the driver alone.
        string testCode = """
            using System;
            using System.IO;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, MemoryStream stream)
                    {
                        await using (BiDiDriver scoped = new())
                        {
                            await scoped.StartAsync(url);
                        }

                        BiDiDriver driver = new();
                        using (stream)
                        {
                            Console.WriteLine(stream.Length);
                        }

                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UsingDeclarationForDriver_ReportsNothing()
    {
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
                        await using BiDiDriver driver = new();
                        await driver.StartAsync(url);
                        await driver.Session.StatusAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposedOrReboundInsideNestedFunction_ReportsNothing()
    {
        // A nested function runs when its delegate is invoked, so neither the dispose nor the rebinding
        // can be placed in this method's execution order.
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
                        BiDiDriver disposedInLambda = new();
                        Func<ValueTask> release = async () => await disposedInLambda.DisposeAsync();
                        await release();
                        await disposedInLambda.StartAsync(url);

                        BiDiDriver reboundInLambda = new();
                        await reboundInLambda.DisposeAsync();
                        Action rebind = () => reboundInLambda = new BiDiDriver();
                        rebind();
                        await reboundInLambda.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UsedInsideNestedFunctionAfterDispose_ReportsNothing()
    {
        // The lambda body is not judged against the disposal state at the point the lambda is written.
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
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        Func<Task> restart = async () => await driver.StartAsync(url);
                        await restart();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task PassedByReference_ReportsNothing()
    {
        // A by-reference parameter lets the callee rebind the caller's variable, so the state is unknown.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void Replace(ref BiDiDriver driver)
                    {
                        driver = new BiDiDriver();
                    }

                    public void Increment(ref int value)
                    {
                        value++;
                    }

                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new();
                        int counter = 0;
                        this.Increment(ref counter);
                        await driver.DisposeAsync();
                        this.Replace(ref driver);
                        await driver.StartAsync(url);
                        Console.WriteLine(counter);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task PassedByValueAfterDispose_ReportsError()
    {
        // Passing the driver by value cannot change which object the variable names, and nothing the
        // callee does can undo disposal, so an ordinary argument does not stop the tracking.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void Inspect(BiDiDriver driver)
                    {
                    }

                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        this.Inspect(driver);
                        await {|#0:driver.StartAsync(url)|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "StartAsync"));
    }

    [Fact]
    public async Task NonDriverReceiversAndFieldDriver_ReportNothing()
    {
        // Only a local driver variable is tracked: a field reached through 'this' and a receiver of
        // another type are both left alone.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private BiDiDriver driver = new();

                    public async Task TestMethod(string url)
                    {
                        BiDiDriver local = new();
                        string text = "value";
                        await local.DisposeAsync();
                        await this.driver.DisposeAsync();
                        await this.driver.StartAsync(url);
                        Console.WriteLine(text.ToUpperInvariant());
                        Console.WriteLine(nameof(local));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task InvocationsBeforeAnyDriverDeclaration_ReportNothing()
    {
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
                        Console.WriteLine("before");
                        BiDiDriver driver = new();
                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task CustomModuleCommandAfterDispose_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using TestApp;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        CustomDriver driver = new();
                        await driver.DisposeAsync();
                        await {|#0:driver.Custom.SendAsync()|};
                    }
                }
            }
            """ + CustomDriverDeclarations;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "SendAsync"));
    }

    [Fact]
    public async Task CustomModuleNonCommandMembersAfterDispose_ReportNothing()
    {
        // A module member that is not a command reaches no disposal guard: it neither ends in Async nor
        // returns a Task of a CommandResult.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using TestApp;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        CustomDriver driver = new();
                        await driver.DisposeAsync();
                        driver.Custom.DoWork();
                        int value = await driver.Custom.ComputeAsync();
                        Console.WriteLine(value);
                    }
                }
            }
            """ + CustomDriverDeclarations;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposingDriverMemberDoesNotDisposeDriver_ReportsNothing()
    {
        // The disposal that matters is the driver's own; disposing something the driver exposes is
        // neither a disposal of the driver nor, once the driver really is disposed, a use of it.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using TestApp;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        CustomDriver driver = new();
                        await driver.Resource.DisposeAsync();
                        await driver.StartAsync(url);
                        await driver.DisposeAsync();
                        await driver.Resource.DisposeAsync();
                    }
                }
            }
            """ + CustomDriverDeclarations;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task DisposeInElseBranchOnly_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool keepOpen)
                    {
                        BiDiDriver driver = new();
                        if (keepOpen)
                        {
                            Console.WriteLine("keeping");
                        }
                        else
                        {
                            await driver.DisposeAsync();
                        }

                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task LateBoundInvocation_ReportsNothing()
    {
        // A dynamic invocation resolves to no symbol, so there is nothing for the rule to classify.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, dynamic helper)
                    {
                        BiDiDriver driver = new();
                        helper.Prepare();
                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UseAfterDisposeInTopLevelProgram_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            BiDiDriver driver = new();
            await driver.DisposeAsync();
            await {|#0:driver.StartAsync("ws://localhost:9222")|};
            """;

        RealAssemblyAnalyzerTest<BiDiDriver029_DriverUseAfterDisposalAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(CreateExpected(0, "StartAsync"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    private static DiagnosticResult CreateExpected(int location, string methodName)
    {
        return new DiagnosticResult(
            BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(location)
            .WithArguments(methodName, "driver");
    }

    [Fact]
    public async Task ModuleCommandAfterDisposeInsideForLoop_ReportsNothing()
    {
        // A for loop's body may run zero times, so a disposal inside it does not make the driver
        // certainly disposed for the code after the loop.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(int count)
                    {
                        BiDiDriver driver = new();
                        for (int i = 0; i < count; i++)
                        {
                            await driver.DisposeAsync();
                            break;
                        }

                        await driver.Session.StatusAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task ModuleCommandAfterDisposeInsideForeachLoop_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string[] urls)
                    {
                        BiDiDriver driver = new();
                        foreach (string url in urls)
                        {
                            await driver.DisposeAsync();
                            break;
                        }

                        await driver.Session.StatusAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task ModuleCommandAfterDisposeInsideLoopBody_ReportsError()
    {
        // Within one execution of the body the disposal is certain, so a use later in the same body is
        // reported exactly as it would be in straight-line code.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool flag)
                    {
                        BiDiDriver driver = new();
                        while (flag)
                        {
                            await driver.DisposeAsync();
                            await {|#0:driver.Session.StatusAsync()|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task ModuleCommandAfterDisposeBeforeLoop_ReportsError()
    {
        // A driver already disposed before the loop stays disposed whether or not the body runs.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string[] urls)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        foreach (string url in urls)
                        {
                            Console.WriteLine(url);
                        }

                        await {|#0:driver.Session.StatusAsync()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a command called through a local holding one of the driver's modules is reported
    /// after the driver has been disposed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CommandThroughModuleAlias_AfterDisposal_ReportsError()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        BrowsingContextModule context = driver.BrowsingContext;
                        await driver.StartAsync("ws://localhost:9222");
                        await context.GetTreeAsync();
                        await driver.DisposeAsync();
                        await {|#0:context.GetTreeAsync()|};
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver029_DriverUseAfterDisposalAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        testState.ExpectedDiagnostics.Add(new DiagnosticResult(
            BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync", "driver"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UseAfterTryWhoseFinallyDisposes_ReportsError()
    {
        // A finally runs however the try ends, so its DisposeAsync certainly leaves the driver disposed for the use that follows.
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
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync(url);
                        }
                        finally
                        {
                            await driver.DisposeAsync();
                        }

                        await {|#0:driver.Session.StatusAsync()|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "StatusAsync"));
    }

    [Fact]
    public async Task UseInFinallyAfterDisposeInTry_ReportsNothing()
    {
        // The finally may run after an exception thrown before the DisposeAsync in the try, so the use in it is not certain to follow disposal.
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
                        BiDiDriver driver = new();
                        try
                        {
                            await driver.StartAsync(url);
                            await driver.DisposeAsync();
                        }
                        finally
                        {
                            await driver.Session.StatusAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UseAfterConditionalExpressionsThatMayDispose_ReportsNothing()
    {
        // Only one arm of a conditional expression runs, so a dispose in either arm may not have run.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool retry, int mode)
                    {
                        BiDiDriver driver = new();
                        await (retry ? driver.DisposeAsync().AsTask() : Task.CompletedTask);
                        await (retry ? Task.CompletedTask : driver.DisposeAsync().AsTask());
                        await driver.Session.StatusAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UseAfterSwitchExpressionThatDisposesInEveryArm_ReportsError()
    {
        // Every arm of the switch expression disposes the driver, including the one guarded by a when clause, so it is disposed on every path.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool retry, int mode)
                    {
                        BiDiDriver driver = new();
                        await (mode switch
                        {
                            1 when retry => driver.DisposeAsync().AsTask(),
                            _ => driver.DisposeAsync().AsTask(),
                        });
                        await {|#0:driver.Session.StatusAsync()|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "StatusAsync"));
    }

    [Fact]
    public async Task UseAfterEmptySwitchExpression_ReportsError()
    {
        // A switch expression with no arms always throws, so it adds no path and leaves the driver disposed.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool retry, int mode)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        #pragma warning disable CS8509
                        Task pending = mode switch { };
                        #pragma warning restore CS8509
                        await pending;
                        await {|#0:driver.Session.StatusAsync()|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "StatusAsync"));
    }

    [Fact]
    public async Task UseAfterCoalesceThatMayDispose_ReportsNothing()
    {
        // The right operand of ?? runs only when the left is null, so the dispose in it may not have run.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool retry, int mode)
                    {
                        BiDiDriver driver = new();
                        Task pending = null;
                        await (pending ?? driver.DisposeAsync().AsTask());
                        await driver.Session.StatusAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UseAfterCoalesceAssignmentThatMayDispose_ReportsNothing()
    {
        // The right operand of ??= runs only when the variable is null, so the dispose in it may not have run.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool retry, int mode)
                    {
                        BiDiDriver driver = new();
                        Task pending = null;
                        pending ??= driver.DisposeAsync().AsTask();
                        await pending;
                        await driver.Session.StatusAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UseAfterCoalesceFollowingDisposal_ReportsError()
    {
        // A ?? that does not rebind the driver leaves a driver disposed before it disposed afterwards.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool retry, int mode)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        Task pending = null;
                        await (pending ?? Task.CompletedTask);
                        await {|#0:driver.Session.StatusAsync()|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, CreateExpected(0, "StatusAsync"));
    }

    /// <summary>
    /// Tests that disposal and later use are both recognized through wrapped receivers: the null-forgiving
    /// operator and a null-conditional access name the same driver as a bare receiver does.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UseAfterDisposeThroughWrappedReceivers_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver? driver = new();
                        await driver!.DisposeAsync();
                        await (driver?{|#0:.Session.StatusAsync()|} ?? Task.FromResult<StatusCommandResult>(null!));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that disposing a driver through a cast to <see cref="System.IAsyncDisposable"/> counts as disposal.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CommandAfterDisposalThroughIAsyncDisposableCast_ReportsError()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await ((IAsyncDisposable)driver).DisposeAsync();
                        await {|#0:driver.Session.StatusAsync()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a method named DisposeAsync reached through one of the driver's modules is not taken for
    /// the driver's own disposal.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsyncOnObjectOtherThanDriver_NotTreatedAsDisposal_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public static class ModuleExtensions
                {
                    public static ValueTask DisposeAsync(this WebDriverBiDi.Session.SessionModule module) => default;
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.Session.DisposeAsync();
                        await driver.Session.StatusAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task DynamicArgumentOnTrackedDriver_BindsToNoSymbol_NoDiagnostic()
    {
        // A call with a dynamic argument is late-bound, so it resolves to no method symbol at all.
        // The receiver still roots in a tracked driver, so the call reaches the bind and must be
        // abandoned there rather than classified.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        dynamic parameters = null!;
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        await driver.ExecuteCommandAsync(parameters);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task Use_OnSameNameForEachVariableAfterDisposedSiblingLocal_ReportsNothing()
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
                    public async Task TestMethod(string url, List<BiDiDriver> drivers)
                    {
                        {
                            BiDiDriver driver = new BiDiDriver();
                            await driver.DisposeAsync();
                        }

                        foreach (BiDiDriver driver in drivers)
                        {
                            await driver.StartAsync(url);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task Use_OnSameNamePatternVariableAfterDisposedSiblingLocal_ReportsNothing()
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
                            await driver.DisposeAsync();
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

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UseOfVariableSharingNameOfEarlierDisposedLocal_ReportsNothing()
    {
        // A field, a case pattern variable, a switch expression arm variable and a query range variable are each a
        // different variable from the disposed local that shared the name.
        string testCode = """
            using System.Collections.Generic;
            using System.Linq;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private BiDiDriver driver = new BiDiDriver();

                    public async Task TestMethod(string url, object candidate, List<BiDiDriver> drivers)
                    {
                        {
                            BiDiDriver driver = new BiDiDriver();
                            await driver.DisposeAsync();
                        }

                        await driver.StartAsync(url);

                        switch (candidate)
                        {
                            case BiDiDriver driver:
                                await driver.StartAsync(url);
                                break;
                        }

                        Task started = candidate switch
                        {
                            BiDiDriver driver => driver.StartAsync(url),
                            _ => Task.CompletedTask,
                        };

                        IEnumerable<Task> starts = from driver in drivers select driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UseAfterRebindingTheWalkCouldNotSee_ReportsOnlyCertainUses()
    {
        // A use reached only on a later iteration follows the rebinding at the end of the earlier one; a use that runs
        // on every iteration fails on the first. A deconstruction rebinds its targets, and an alias read before the
        // driver variable was rebound keeps the old driver's module.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool flag)
                    {
                        BiDiDriver later = new BiDiDriver();
                        await later.DisposeAsync();
                        for (int i = 0; i < 2; i++)
                        {
                            if (i > 0)
                            {
                                await later.StartAsync(url);
                            }

                            later = new BiDiDriver();
                        }

                        BiDiDriver every = new BiDiDriver();
                        await every.DisposeAsync();
                        for (int i = 0; i < 2; i++)
                        {
                            await {|#0:every.StartAsync(url)|};
                            every = new BiDiDriver();
                        }

                        BiDiDriver repeated = new BiDiDriver();
                        await repeated.DisposeAsync();
                        do
                        {
                            if (flag)
                            {
                                await repeated.StartAsync(url);
                            }

                            repeated = new BiDiDriver();
                        }
                        while (flag);

                        BiDiDriver once = new BiDiDriver();
                        do
                        {
                            await once.DisposeAsync();
                        }
                        while (flag);

                        await {|#1:once.StartAsync(url)|};

                        BiDiDriver first = new BiDiDriver();
                        BiDiDriver second = new BiDiDriver();
                        await first.DisposeAsync();
                        (first, second) = (second, first);
                        await first.StartAsync(url);

                        BiDiDriver aliased = new BiDiDriver();
                        SessionModule session = aliased.Session;
                        aliased = new BiDiDriver();
                        await aliased.DisposeAsync();
                        await session.StatusAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "every"),
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1).WithArguments("StartAsync", "once"));
    }

    [Fact]
    public async Task UseOfMemberTheLibraryDoesNotImplement_ReportsNothing()
    {
        // A consumer's own host, and a derived driver's override, need not reach the library's disposal guard. A derived
        // driver that does not override the member still runs the library's.
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        CustomHost host = new CustomHost();
                        await host.DisposeAsync();
                        await host.StartAsync(url);

                        IBiDiModuleHost hostInterface = new CustomHost();
                        await ((IAsyncDisposable)hostInterface).DisposeAsync();
                        hostInterface.RegisterEvent<string>("custom.event", info => Task.CompletedTask);

                        OverridingDriver overriding = new OverridingDriver();
                        await overriding.DisposeAsync();
                        await overriding.StartAsync(url);

                        BiDiDriver overridingBase = new OverridingDriver();
                        await overridingBase.DisposeAsync();
                        await overridingBase.StartAsync(url);

                        BiDiDriver leaf = new LeafDriver();
                        await leaf.DisposeAsync();
                        await leaf.StartAsync(url);

                        BiDiDriver plain = new PlainDriver();
                        await plain.DisposeAsync();
                        await {|#0:plain.StartAsync(url)|};
                    }
                }

                public sealed class CustomHost : IBiDiModuleHost, IAsyncDisposable
                {
                    public Task StartAsync(string url) => Task.CompletedTask;

                    public Task<T> ExecuteCommandAsync<T>(CommandParameters<T> commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
                        where T : CommandResult => throw new NotSupportedException();

                    public Task<T> ExecuteCommandAsync<T>(CommandParameters commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
                        where T : CommandResult => throw new NotSupportedException();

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

                public class OverridingDriver : BiDiDriver
                {
                    public override Task StartAsync(string connectionString, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }

                public class LeafDriver : OverridingDriver
                {
                    public override Task StartAsync(string connectionString, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }

                public class PlainDriver : BiDiDriver
                {
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "plain"));
    }

    [Fact]
    public async Task UseAfterSwitchWhoseEverySectionDisposes_WithDefault_ReportsError()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, int value)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        switch (value)
                        {
                            case 1:
                                await driver.DisposeAsync();
                                break;
                            default:
                                await driver.DisposeAsync();
                                break;
                        }

                        await {|#0:driver.StartAsync(url)|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "driver"));
    }

    [Fact]
    public async Task UseAfterLoopOrSwitchLeftByJumpBeforeDispose_ReportsNothing()
    {
        // A break leaves a loop or a switch with the state it is reached with, and a continue ends the iteration with it,
        // so the disposal that follows the jump has not certainly run.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task DoBreak(string url, bool keep)
                    {
                        BiDiDriver driver = new();
                        do
                        {
                            if (keep)
                            {
                                break;
                            }

                            await driver.DisposeAsync();
                        }
                        while (false);

                        await driver.StartAsync(url);
                    }

                    public async Task DoContinue(string url, bool keep)
                    {
                        BiDiDriver driver = new();
                        do
                        {
                            if (keep)
                            {
                                continue;
                            }

                            await driver.DisposeAsync();
                        }
                        while (false);

                        await driver.StartAsync(url);
                    }

                    public async Task SwitchBreak(string url, int kind, bool keep)
                    {
                        BiDiDriver driver = new();
                        switch (kind)
                        {
                            case 1:
                                if (keep)
                                {
                                    break;
                                }

                                await driver.DisposeAsync();
                                break;
                            default:
                                await driver.DisposeAsync();
                                break;
                        }

                        await driver.StartAsync(url);
                    }

                    public async Task WhileBreak(string url, bool more, bool done)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        while (more)
                        {
                            driver = new BiDiDriver();
                            if (done)
                            {
                                break;
                            }

                            await driver.DisposeAsync();
                        }

                        await driver.StartAsync(url);
                    }

                    public async Task Goto(string url, bool keep)
                    {
                        BiDiDriver driver = new();
                        if (keep)
                        {
                            goto start;
                        }

                        await driver.DisposeAsync();
                        return;
                    start:
                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UseAfterDoLoopLeftDisposedOnEveryWayOut_ReportsError()
    {
        // The loop is left through its break or its condition, and the driver is disposed on both.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool more, bool done)
                    {
                        BiDiDriver driver = new();
                        do
                        {
                            await driver.DisposeAsync();
                            if (done)
                            {
                                break;
                            }
                        }
                        while (more);

                        await {|#0:driver.StartAsync(url)|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "driver"));
    }

    [Fact]
    public async Task UseInNestedLoops_JudgedByTheIterationsOfEveryLoopAndReportedOnce()
    {
        // A loop inside a loop is walked again for each walk of the outer one. A use in it is still reported once, and
        // still allows for a later iteration of any loop around it.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task AlreadyDisposed(string url, int count, bool flag)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        for (int i = 0; i < count; i++)
                        {
                            for (int j = 0; j < count; j++)
                            {
                                for (int k = 0; k < count; k++)
                                {
                                    if (flag)
                                    {
                                        await {|#0:driver.StartAsync(url)|};
                                    }
                                }
                            }
                        }
                    }

                    public async Task ReplacedByAnEarlierIterationOfTheOutermostLoop(string url, int count, bool flag)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        for (int i = 0; i < count; i++)
                        {
                            for (int j = 0; j < count; j++)
                            {
                                for (int k = 0; k < count; k++)
                                {
                                    if (flag)
                                    {
                                        await driver.StartAsync(url);
                                    }
                                }
                            }

                            if (flag)
                            {
                                driver = new BiDiDriver();
                            }
                        }
                    }

                    public async Task DisposedByEveryIterationOfTheInnermostLoop(string url, int count, bool flag)
                    {
                        BiDiDriver driver = new();
                        foreach (int outer in new int[count])
                        {
                            foreach (int middle in new int[count])
                            {
                                do
                                {
                                    if (flag)
                                    {
                                        driver = new BiDiDriver();
                                    }

                                    await driver.DisposeAsync();
                                    await {|#1:driver.StartAsync(url)|};
                                }
                                while (flag);
                            }
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "driver"),
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1).WithArguments("StartAsync", "driver"));
    }

    [Fact]
    public async Task UseAfterDispose_OfDriverReboundByDeconstructionInNestedFunctionOrThroughRefLocal_ReportsNothing()
    {
        // A nested function that rebinds the driver may run between the disposal and the use, a deconstruction being one
        // way to rebind it, and so may an assignment through a ref local.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task Deconstruction(string url)
                    {
                        BiDiDriver driver = new();
                        int count = 0;
                        Action reset = () => (driver, count) = (new BiDiDriver(), 1);
                        await driver.DisposeAsync();
                        reset();
                        await driver.StartAsync(url);
                    }

                    public void RefLocal(string url)
                    {
                        BiDiDriver driver = new();
                        int count = 0;
                        ref BiDiDriver alias = ref driver;
                        ref int counter = ref count;
                        driver.DisposeAsync().AsTask().Wait();
                        alias = new BiDiDriver();
                        driver.StartAsync(url).Wait();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task UseAfterDispose_OfDriverOnlyReadInNestedFunctionAssignment_ReportsError()
    {
        // An assignment in a nested function that reads the driver without rebinding it leaves it disposed.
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
                        BiDiDriver driver = new();
                        bool started = false;
                        Action read = () => started = driver.IsStarted;
                        await driver.DisposeAsync();
                        read();
                        await {|#0:driver.StartAsync(url)|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "driver"));
    }

    [Fact]
    public async Task UseAfterLoopLeftByJumpThroughFinallyThatDisposes_ReportsError()
    {
        // A break or a continue that leaves a try statement runs its finally block on the way, so what the block does
        // holds where the jump lands. Every finally block between the jump and where it lands runs, innermost first.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task Break(string url, bool more, bool done)
                    {
                        BiDiDriver driver = new();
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
                                await driver.DisposeAsync();
                            }
                        }
                        while (more);

                        await {|#0:driver.StartAsync(url)|};
                    }

                    public async Task NestedFinallyBlocks(string url, bool more, bool done)
                    {
                        BiDiDriver driver = new();
                        do
                        {
                            try
                            {
                                try
                                {
                                    if (done)
                                    {
                                        continue;
                                    }
                                }
                                finally
                                {
                                    driver = new BiDiDriver();
                                }
                            }
                            finally
                            {
                                await driver.DisposeAsync();
                            }
                        }
                        while (more);

                        await {|#1:driver.StartAsync(url)|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "driver"),
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1).WithArguments("StartAsync", "driver"));
    }

    [Fact]
    public async Task UseAfterLoopLeftByJumpThatRunsNoDisposingFinally_ReportsNothing()
    {
        // Only a jump that leaves a try statement runs its finally block: not one written before the statement, not one
        // that stays inside it, and the last finally block the jump runs decides.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task BreakBeforeTry(string url, bool more, bool done)
                    {
                        BiDiDriver driver = new();
                        do
                        {
                            if (done)
                            {
                                break;
                            }

                            try
                            {
                                await Task.Yield();
                            }
                            finally
                            {
                                await driver.DisposeAsync();
                            }
                        }
                        while (more);

                        await driver.StartAsync(url);
                    }

                    public async Task BreakOfLoopInsideTry(string url, bool more, bool done)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        do
                        {
                            try
                            {
                                while (more)
                                {
                                    if (done)
                                    {
                                        break;
                                    }

                                    driver = new BiDiDriver();
                                }

                                await driver.StartAsync(url);
                            }
                            finally
                            {
                                await driver.DisposeAsync();
                            }
                        }
                        while (more);
                    }

                    public async Task OuterFinallyReplacesTheDriver(string url, bool more, bool done)
                    {
                        BiDiDriver driver = new();
                        do
                        {
                            try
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
                                    await driver.DisposeAsync();
                                }
                            }
                            finally
                            {
                                driver = new BiDiDriver();
                            }
                        }
                        while (more);

                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a using statement whose resource is assigned in its header disposes the assigned driver, not the
    /// one the variable named before.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UsingStatementOverAssignment_ReportsOnlyUseAfterItsBody()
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
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        await using (driver = new BiDiDriver())
                        {
                            await driver.StartAsync(url);
                        }

                        await {|#0:driver.StartAsync(url)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StartAsync", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a driver assigned inside the body of a using statement over the variable is not the one the
    /// statement disposes.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UseAfterUsingStatementThatReplacesItsDriver_ReportsNothing()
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
                        BiDiDriver driver = new();
                        await using (driver)
                        {
                            driver = new BiDiDriver();
                        }

                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a use in the header of a using statement is judged like any other.
    /// </summary>
    /// <param name="resource">The resource of the using statement.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("{|#0:driver.StartAsync(url)|}")]
    [InlineData("Task starting = {|#0:driver.StartAsync(url)|}")]
    public async Task UseInUsingStatementHeaderAfterDisposal_ReportsError(string resource)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        using ({{resource}})
                        {
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StartAsync", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a module read from a field's driver is not judged by the state of an earlier local of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CommandThroughModuleOfFieldNamedAsEarlierLocal_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new();

                    public async Task TestMethod(string url)
                    {
                        {
                            BiDiDriver driver = new();
                            await driver.StartAsync(url);
                            await driver.DisposeAsync();
                        }

                        BrowsingContextModule context = driver.BrowsingContext;
                        await context.GetTreeAsync(new GetTreeCommandParameters());
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that rebinding a driver does not hide a mistake made through a module of another driver of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CommandThroughModuleAlias_WhenEarlierLocalOfSameNameIsRebound_ReportsError()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        {
                            BiDiDriver driver = new();
                            driver = new BiDiDriver();
                            await driver.StartAsync(url);
                        }

                        {
                            BiDiDriver driver = new();
                            await driver.DisposeAsync();
                            BrowsingContextModule context = driver.BrowsingContext;
                            await {|#0:context.GetTreeAsync(new GetTreeCommandParameters())|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that passing a variable by reference does not hide a mistake made with another variable of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Command_WhenEarlierVariableOfSameNameIsPassedByReference_ReportsError()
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
                        {
                            BiDiDriver driver = new();
                            Replace(ref driver);
                        }

                        {
                            BiDiDriver driver = new();
                            await driver.DisposeAsync();
                            await {|#0:driver.Session.StatusAsync()|};
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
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
                        CustomDriver driver = new();
                        await driver.DisposeAsync(true);
                        await driver.Session.StatusAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a disposed driver replaced through a reference is a new driver, however the reference is written.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Replace(ref driver!);")]
    [InlineData("Create(out driver!);")]
    public async Task CommandAfterDriverReplacedThroughWrappedReference_NoDiagnostic(string statement)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.DisposeAsync();
                        {{statement}}
                        await driver.Session.StatusAsync();
                    }

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();

                    private static void Create(out BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a nested function that reads the driver, without disposing or replacing it, does not stop the rule.
    /// </summary>
    /// <param name="statement">The statement under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Action nested = () => Console.WriteLine(driver.IsStarted); await driver.DisposeAsync(); await {|#0:driver.StartAsync(\"ws://localhost\")|};")]
    [InlineData("Func<Task> nested = () => driver.Session.StatusAsync(); await driver.DisposeAsync(); await {|#0:driver.StartAsync(\"ws://localhost\")|};")]
    [InlineData("Func<Task> nested = () => driver.StopAsync(); await driver.DisposeAsync(); await {|#0:driver.StartAsync(\"ws://localhost\")|};")]
    [InlineData("Action nested = () => other = driver; await driver.DisposeAsync(); await {|#0:driver.StartAsync(\"ws://localhost\")|};")]
    [InlineData("Action nested = () => Console.WriteLine(driver); await driver.DisposeAsync(); await {|#0:driver.StartAsync(\"ws://localhost\")|};")]
    [InlineData("Func<Func<ValueTask>> nested = () => driver.DisposeAsync; await driver.DisposeAsync(); await {|#0:driver.StartAsync(\"ws://localhost\")|};")]
    [InlineData("Func<ValueTask> nested = () => driver.DisposeAsync(); await driver.DisposeAsync(); await driver.StartAsync(\"ws://localhost\");")]
    [InlineData("Action nested = () => driver = other; await driver.DisposeAsync(); await driver.StartAsync(\"ws://localhost\");")]
    public async Task DriverReadInANestedFunction_StillReported(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver other)
                {
                    BiDiDriver driver = new BiDiDriver();
                    {{statement}}
                }
            }
            """;

        DiagnosticResult[] expected = statement.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "driver")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a call the library implements is reported through an interface, and on a derived driver that overrides only another overload.
    /// </summary>
    /// <param name="statement">The statement under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("IBiDiModuleHost driver = new BiDiDriver(); await ((IAsyncDisposable)driver).DisposeAsync(); await {|#0:driver.ExecuteCommandAsync(typed)|};")]
    [InlineData("OverridingDriver driver = new OverridingDriver(); await driver.DisposeAsync(); await {|#0:driver.ExecuteCommandAsync(typed)|};")]
    [InlineData("OverridingDriver driver = new OverridingDriver(); await driver.DisposeAsync(); await driver.ExecuteCommandAsync<StatusCommandResult>(untyped);")]
    public async Task CallTheLibraryStillImplements_ReportsError(string statement)
    {
        string testCode = $$"""
            #nullable enable
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public class OverridingDriver : BiDiDriver
            {
                public override Task<T> ExecuteCommandAsync<T>(CommandParameters commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default) => Task.FromResult<T>(null!);
            }

            public class TestClass
            {
                public async Task TestMethod(CommandParameters<StatusCommandResult> typed, CommandParameters untyped)
                {
                    {{statement}}
                }
            }
            """;

        DiagnosticResult[] expected = statement.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("ExecuteCommandAsync", "driver")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a disposal or a use in a LINQ query, which runs when the query is enumerated, is not judged where it is
    /// written.
    /// </summary>
    /// <param name="statements">The statements under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("IEnumerable<ValueTask> disposals = from url in urls select driver.DisposeAsync(); await driver.StartAsync(urls[0]);")]
    [InlineData("await driver.DisposeAsync(); IEnumerable<Task> starts = from url in urls select driver.StartAsync(url); driver = new();")]
    [InlineData("await driver.DisposeAsync(); BiDiDriver[] drivers = (from url in urls select driver = new BiDiDriver()).ToArray(); await driver.StartAsync(urls[0]);")]
    public async Task DisposalOrUseInQuery_NoDiagnostic(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(string[] urls)
                {
                    BiDiDriver driver = new();
                    {{statements}}
                    await Task.Yield();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Theory]
    [InlineData("driver = Replace(driver.DisposeAsync()); await driver.StartAsync(url);")]
    [InlineData("notes?.Note(driver.DisposeAsync()); await driver.StartAsync(url);")]
    [InlineData("notes?.Note(null)?.Equals(driver.DisposeAsync()); await driver.StartAsync(url);")]
    [InlineData("driver?.Equals(other.DisposeAsync()); await other.StartAsync(url);")]
    [InlineData("await driver.DisposeAsync(); for (int i = 0; i < 2; driver = new BiDiDriver(), i++) { if (i == 0) { continue; } await driver.StartAsync(url); }")]
    [InlineData("await driver.DisposeAsync(); notes?.Note(driver = new BiDiDriver()); await driver.StartAsync(url);")]
    public async Task UseOfDriverThatMayNotBeDisposed_ReportsNothing(string statements)
    {
        // In each, a replacement, a continue or a null receiver keeps the disposal from certainly applying to the driver used.
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, TestClass notes)
                    {
                        BiDiDriver driver = new();
                        BiDiDriver other = new();
                        {{statements}}
                    }

                    public static BiDiDriver Replace(object disposal) => new();

                    public object Note(object disposal) => disposal;
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }

    [Theory]
    [InlineData("await driver.DisposeAsync(); driver = Replace({|#0:driver.StartAsync(url)|});")]
    [InlineData("if (driver?.DisposeAsync() is not null) { } await {|#0:driver.StartAsync(url)|};")]
    [InlineData("(driver!)?.DisposeAsync(); await {|#0:driver.StartAsync(url)|};")]
    [InlineData("await driver.DisposeAsync(); notes?.Note({|#0:driver.StartAsync(url)|});")]
    [InlineData("await driver.DisposeAsync(); for (int i = 0; i < 2; i++) { if (i == 0) { continue; } await {|#0:driver.StartAsync(url)|}; }")]
    [InlineData("await driver.DisposeAsync(); while (true) { while (url is null) { continue; } await {|#0:driver.StartAsync(url)|}; driver = new BiDiDriver(); }")]
    public async Task UseOfDriverCertainlyDisposed_ReportsError(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, TestClass notes)
                    {
                        BiDiDriver driver = new();
                        {{statements}}
                    }

                    public static BiDiDriver Replace(object disposal) => new();

                    public object Note(object disposal) => disposal;
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "driver"));
    }

    [Theory]
    [InlineData("BiDiDriver driver = new(); await using (driver.ConfigureAwait(false)) { } await {|#0:driver.StartAsync(url)|};")]
    [InlineData("BiDiDriver driver = new(); await using ((driver!).ConfigureAwait(false)) { } await {|#0:driver.StartAsync(url)|};")]
    [InlineData("BiDiDriver driver; await using ((driver = new BiDiDriver()).ConfigureAwait(false)) { } await {|#0:driver.StartAsync(url)|};")]
    [InlineData("BiDiDriver driver = new(); await using (ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false)) { } await {|#0:driver.StartAsync(url)|};")]
    [InlineData("BiDiDriver driver = new(); { await using ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false); } await {|#0:driver.StartAsync(url)|};")]
    [InlineData("BiDiDriver driver = new(); { await using IAsyncDisposable resource = driver; await driver.StartAsync(url); } await {|#0:driver.StartAsync(url)|};")]
    [InlineData("BiDiDriver driver = new(); { await using IAsyncDisposable resource = (driver = new BiDiDriver()); } await {|#0:driver.StartAsync(url)|};")]
    [InlineData("BiDiDriver driver = new(); { driver = new(); await using ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false); } await {|#0:driver.StartAsync(url)|};")]
    [InlineData("BiDiDriver driver = new(); try { await using ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false); } finally { } await {|#0:driver.StartAsync(url)|};")]
    [InlineData("BiDiDriver driver = new(); if (url.Length > 1) { await using ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false); } else { await driver.DisposeAsync(); } await {|#0:driver.StartAsync(url)|};")]
    public async Task UseAfterConfiguredAwaitUsing_ReportsError(string statements)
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
                    public async Task TestMethod(string url)
                    {
                        {{statements}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "driver"));
    }

    /// <summary>
    /// Tests a use that the end of a block holding a <c>using</c> declaration over the driver does not certainly precede.
    /// </summary>
    /// <param name="statements">The statements after the driver's declaration.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("{ await using ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false); await driver.StartAsync(url); }")]
    [InlineData("{ await using ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false); driver = new(); } await driver.StartAsync(url);")]
    [InlineData("{ await using ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false); } driver = new(); await driver.StartAsync(url);")]
    [InlineData("{ await using BiDiDriver scoped = new(); } await driver.StartAsync(url);")]
    [InlineData("if (url.Length > 1) { await using ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false); } await driver.StartAsync(url);")]
    [InlineData("try { await using ConfiguredAsyncDisposable resource = driver.ConfigureAwait(false); } catch (Exception) { await driver.StartAsync(url); }")]
    public async Task UseNotCertainlyAfterUsingDeclaration_NoDiagnostic(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Runtime.CompilerServices;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(string url)
                {
                    BiDiDriver driver = new();
                    {{statements}}
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(testCode);
    }
}
