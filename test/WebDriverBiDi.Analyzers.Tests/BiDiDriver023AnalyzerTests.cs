// <copyright file="BiDiDriver023AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver023 analyzer that detects module command calls inside event handlers.
/// </summary>
public class BiDiDriver023AnalyzerTests
{
    /// <summary>
    /// Tests that a module command call inside an event handler reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithModuleCommand_ReportsWarning()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a non-async Task-returning lambda with RunHandlerAsynchronously still reports the
    /// module command, using the message that explains the option does not offload a synchronous body.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_NonAsyncTaskLambda_WithRunHandlerAsynchronously_ReportsSynchronousBodyWarning()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(
                            args => {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|},
                            ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Module command 'NavigateAsync' is called inside an event handler. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' does not offload the synchronous body of a Task-returning handler; make the handler 'async' so the command is issued from a continuation rather than on the dispatching thread.");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that when RunHandlerAsynchronously is set on an async handler, a module command issued after the
    /// handler's first await is not reported, because it is issued from a continuation.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithRunHandlerAsynchronously_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a non-AddObserver invocation is not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonAddObserverInvocation_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Func<EntryAddedEventArgs, Task> handler = async args =>
                        {
                            await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        };
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a method returning non-EventObserver is not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MethodReturningNonEventObserver_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class CustomObservable
                {
                    public void AddObserver(Func<EntryAddedEventArgs, Task> handler) { }
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var obs = new CustomObservable();
                        obs.AddObserver(async args =>
                        {
                            await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that multiple module commands in one handler report multiple warnings.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithMultipleModuleCommands_ReportsMultipleWarnings()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://a.com"))|};
                            await {|#1:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://b.com"))|};
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected1 = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        DiagnosticResult expected2 = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected1);
        testState.ExpectedDiagnostics.Add(expected2);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a named method reference containing a module command reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NamedMethodHandler_WithModuleCommand_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver driver = null!;

                    private async Task HandleEntry(EntryAddedEventArgs args)
                    {
                        await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
                    }

                    public void TestMethod(BiDiDriver d)
                    {
                        driver = d;
                        var observer = d.Log.OnEntryAdded.AddObserver(HandleEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a member-access method reference containing a module command reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MemberAccessMethodReference_WithModuleCommand_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver driver = null!;

                    private async Task HandleEntry(EntryAddedEventArgs args)
                    {
                        await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
                    }

                    public void TestMethod(BiDiDriver d)
                    {
                        driver = d;
                        var observer = d.Log.OnEntryAdded.AddObserver(this.HandleEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a local function containing a module command reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task LocalFunctionHandler_WithModuleCommand_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        async Task HandleEntry(EntryAddedEventArgs args)
                        {
                            await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
                        }

                        var observer = driver.Log.OnEntryAdded.AddObserver(HandleEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a parenthesized lambda handler with a module command reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParenthesizedLambdaHandler_WithModuleCommand_ReportsWarning()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async (args) =>
                        {
                            await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler with no module commands does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithNoModuleCommands_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            Console.WriteLine("event received");
                            await Task.Delay(10);
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that reading a non-Task-returning module member (a property) does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithNonTaskReturningModuleMethod_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            string name = driver.BrowsingContext.ModuleName;
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a custom class ending in "Module" without the Module base class is not flagged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithCustomModuleNotInheritingModule_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class FakeModule
                {
                    public Task<string> DoStuffAsync() => Task.FromResult("ok");
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var fake = new FakeModule();
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await fake.DoStuffAsync();
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver with no arguments is not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_NoArguments_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class NoArgObservable
                {
                    public EventObserver<EntryAddedEventArgs> AddObserver() => null!;
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        var obs = new NoArgObservable();
                        var observer = obs.AddObserver();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a module command in a deep inheritance hierarchy is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithDeepInheritanceModuleCommand_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public abstract class BaseModule : Module
                {
                    protected BaseModule(IBiDiModuleHost executor) : base(executor) { }
                }

                public class ConcreteModule : BaseModule
                {
                    public ConcreteModule(IBiDiModuleHost executor) : base(executor) { }
                    public override string ModuleName => "concrete";
                    public Task<string> DoWorkAsync() => Task.FromResult("done");
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        IBiDiModuleHost executor = driver;
                        var module = new ConcreteModule(executor);
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await {|#0:module.DoWorkAsync()|};
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("DoWorkAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver with an unresolved method symbol is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_UnresolvedMethodSymbol_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class BrokenObservable
                {
                    // No AddObserver defined
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var obs = new BrokenObservable();
                        obs.{|CS1061:AddObserver|}(async args =>
                        {
                            await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a module method returning plain Task (not generic) is not flagged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithNonGenericTaskModuleMethod_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class UtilModule : Module
                {
                    public UtilModule(IBiDiModuleHost executor) : base(executor) { }
                    public override string ModuleName => "util";
                    public Task RunAsync() => Task.CompletedTask;
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var module = new UtilModule(driver);
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await module.RunAsync();
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an invocation expression used as the handler argument is not analyzed
    /// because GetHandlerBody reaches its default null arm (the expression is not a lambda
    /// or identifier/member-access method group).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_HandlerReturnedByInvocation_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private static Func<EntryAddedEventArgs, Task> GetHandler(BiDiDriver driver) =>
                        async args => await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));

                    public void TestMethod(BiDiDriver driver)
                    {
                        // The argument is an InvocationExpressionSyntax — not a lambda or method group —
                        // so GetHandlerBody returns null and no diagnostic is reported.
                        var observer = driver.Log.OnEntryAdded.AddObserver(GetHandler(driver));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a local Func variable passed as the handler is not analyzed when it is not initialized with a
    /// lambda, because the body of the delegate it holds cannot be found.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_LocalFuncVariableNotInitializedWithLambda_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Func<EntryAddedEventArgs, Task> fn = CreateHandler(driver);
                        var observer = driver.Log.OnEntryAdded.AddObserver(fn);
                    }

                    private static Func<EntryAddedEventArgs, Task> CreateHandler(BiDiDriver driver)
                    {
                        return async e =>
                        {
                            await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        };
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a named method with an expression body containing a module command reports a warning.
    /// Covers the expression-body (non-block) branch of GetMethodBodyFromSymbol.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NamedMethod_ExpressionBody_WithModuleCommand_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver driver = null!;

                    private Task HandleEntry(EntryAddedEventArgs args) =>
                        {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};

                    public void TestMethod(BiDiDriver d)
                    {
                        driver = d;
                        var observer = d.Log.OnEntryAdded.AddObserver(HandleEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a local function with an expression body containing a module command reports a warning.
    /// Covers the expression-body (non-block) branch of GetMethodBodyFromSymbol for local functions.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task LocalFunction_ExpressionBody_WithModuleCommand_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Task HandleEntry(EntryAddedEventArgs args) =>
                            {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};

                        var observer = driver.Log.OnEntryAdded.AddObserver(HandleEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddDataCollectorFilter_WithModuleCommand_ReportsWarning()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var collector = driver.Log.OnEntryAdded.AddDataCollector(args =>
                        {
                            {|#0:driver.BrowsingContext.GetTreeAsync(new GetTreeCommandParameters())|};
                            return true;
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Module command 'GetTreeAsync' is called inside a data collector filter. The filter decides whether to keep an event and runs on the thread dispatching it; it takes no handler options, so the command cannot be offloaded. Collect the event and issue the command where the collected data is read.");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddDataCollectorFilter_WithoutModuleCommand_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var collector = driver.Log.OnEntryAdded.AddDataCollector(args => args.Level == WebDriverBiDi.Log.LogLevel.Error);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that SupportedDiagnostics contains BIDI023.
    /// </summary>
    [Fact]
    public void SupportedDiagnostics_ContainsBIDI023()
    {
        BiDiDriver023_ModuleCommandInEventHandlerAnalyzer analyzer = new();
        System.Collections.Immutable.ImmutableArray<DiagnosticDescriptor> diagnostics = analyzer.SupportedDiagnostics;

        // Four descriptors share the ID: the default message, the message used when
        // RunHandlerAsynchronously is present but the handler body is synchronous, the message used
        // when the option is present and the operation runs before an async handler's first await, and
        // the message for a data collector's filter, which has no such option.
        Assert.Equal(4, diagnostics.Length);
        Assert.All(diagnostics, descriptor => Assert.Equal(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, descriptor.Id));
    }

    /// <summary>
    /// Tests that calling a module method returning plain Task (not generic) in an event
    /// handler does not report — exercises namedReturn.IsGenericType false.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ModuleCommandInEventHandler_PlainTaskMethod_DoesNotReport()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class BrowserModule : Module
                {
                    public BrowserModule(IBiDiModuleHost executor) : base(executor) { }
                    public override string ModuleName => "browser";

                    // Returns plain non-generic Task — IsGenericType is false.
                    public Task DoWorkAsync() => Task.CompletedTask;
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var browser = new BrowserModule(driver);
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async (e) =>
                            {
                                await browser.DoWorkAsync();
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an expression-bodied regular method reference as handler is analysed —
    /// exercises the MethodDeclarationSyntax Body==null path in GetMethodBodyFromSymbol.
    /// BIDI023 does not check IsAsyncHandler, so it calls GetHandlerBody for all expressions.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ModuleCommandInEventHandler_ExpressionBodiedMethodRef_ReportsDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver _driver;

                    public TestClass(BiDiDriver driver) { _driver = driver; }

                    // Expression-bodied method — Body is null, ExpressionBody is non-null.
                    // When passed as a method reference, BIDI023 calls GetHandlerBody on it.
                    private Task Handle(EntryAddedEventArgs e) =>
                        {|#0:_driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};

                    public void Setup()
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            _driver.Log.OnEntryAdded.AddObserver(Handle);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an expression-bodied local function as handler is analysed —
    /// exercises the LocalFunctionStatementSyntax Body==null path in GetMethodBodyFromSymbol.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ModuleCommandInEventHandler_ExpressionBodiedLocalFunctionRef_ReportsDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void Setup(BiDiDriver driver)
                    {
                        // Expression-bodied local function — Body is null, ExpressionBody non-null.
                        Task Handle(EntryAddedEventArgs e) =>
                            {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};

                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(Handle);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a module command returning a generic Task is flagged inside an event handler —
    /// exercises IsModuleCommandMethod's Task generic check on a user module deriving from Module.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task IsModuleCommandMethod_GenericTaskReturn_ReportsDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class MyResult { }

                public class MyModule : Module
                {
                    public MyModule(IBiDiModuleHost executor) : base(executor) { }
                    public override string ModuleName => "my";

                    // Task<T> return — IsModuleCommandMethod should return true.
                    public Task<MyResult> DoCommandAsync() => Task.FromResult(new MyResult());
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var module = new MyModule(driver);
                        using EventObserver<EntryAddedEventArgs> obs =
                            driver.Log.OnEntryAdded.AddObserver(async (e) =>
                            {
                                await {|#0:module.DoCommandAsync()|};
                            });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("DoCommandAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler resolved to a declaration with neither a block body nor an expression
    /// body (an interface method declaration) is skipped rather than crashing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ModuleCommandInEventHandler_InterfaceMethodRef_DoesNotReportDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public interface IHandler
                {
                    // A declaration only: Body and ExpressionBody are both null.
                    Task HandleAsync(EntryAddedEventArgs e);
                }

                public class TestClass
                {
                    public void Setup(BiDiDriver driver, IHandler handler)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(handler.HandleAsync);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler resolved to an <c>extern</c> local function, which has neither a block
    /// body nor an expression body, is skipped rather than crashing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ModuleCommandInEventHandler_ExternLocalFunctionRef_DoesNotReportDiagnostic()
    {
        string test = """
            using System.Runtime.InteropServices;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void Setup(BiDiDriver driver)
                    {
                        // An extern local function: Body and ExpressionBody are both null.
                        [DllImport("does-not-exist")]
                        static extern Task HandleAsync(EntryAddedEventArgs e);

                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(HandleAsync);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that module methods which do not return <c>Task&lt;T&gt;</c> — a synchronous method
    /// and a non-generic <c>Task</c> method — are not treated as module commands.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ModuleMethodsNotReturningGenericTask_DoNotReportDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class BrowserModule : Module
                {
                    public BrowserModule(IBiDiModuleHost executor) : base(executor) { }
                    public override string ModuleName => "browser";

                    public string Describe() => "browser";

                    public Task PingAsync() => Task.CompletedTask;
                }

                public class TestClass
                {
                    public void Setup(BiDiDriver driver)
                    {
                        var browser = new BrowserModule(driver);
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async e =>
                            {
                                string description = browser.Describe();
                                System.Console.WriteLine(description);
                                await browser.PingAsync();
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a late-bound (<c>dynamic</c>) call inside a handler is skipped, because the
    /// invocation binds to no method symbol.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DynamicInvocationInHandler_DoesNotReportDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void Setup(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async e =>
                            {
                                // Late-bound call: the invocation binds to no method symbol.
                                dynamic value = new object();
                                value.Anything();
                                await Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a method named AddObserver whose return type is not a named type (here an array)
    /// does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// A method named AddObserver whose return type is not a named type (here an array) must not
    /// crash the analyzer (an unchecked cast to INamedTypeSymbol would surface as AD0001); it is
    /// simply not the library's EventObserver-returning AddObserver, so nothing is reported. The real
    /// <c>AddObserver</c> always returns the named <c>EventObserver&lt;T&gt;</c>, so this array-return
    /// lookalike cannot be reproduced against the real API.
    /// </remarks>
    [Fact]
    public async Task AddObserver_WithNonNamedReturnType_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class Widget
                {
                    public int[] AddObserver(Func<int, Task> handler) => new int[0];
                }

                public class TestClass
                {
                    public void TestMethod(Widget widget)
                    {
                        var result = widget.AddObserver(async x => { await Task.CompletedTask; });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a module command issued inside a <c>Task.Run</c> lambda is not reported. The lambda's
    /// body runs when that delegate is invoked, off the dispatching thread — which is the remedy this
    /// rule recommends, so reporting inside it would flag the fix itself.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithModuleCommandInsideTaskRunLambda_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Run(async () =>
                                await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com")));
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    /// <summary>
    /// Tests that a call on a user type deriving from an unrelated base class named <c>Module</c> is
    /// not reported, even inside a genuine event handler. The module test matched the base type by
    /// simple name, so any <c>*Module</c> deriving from any <c>Module</c> was treated as the library's.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithForeignModuleCommand_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace ThirdParty
            {
                public abstract class Module { }

                public class RegistrationModule : Module
                {
                    public Task<int> LoadAsync() => Task.FromResult(0);
                }
            }

            namespace TestApp
            {
                using ThirdParty;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, RegistrationModule registration)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await registration.LoadAsync();
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a module command inside a handler written as an anonymous method reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WrittenAsAnonymousMethod_ReportsWarning()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(async delegate (EntryAddedEventArgs args)
                        {
                            await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that ExecuteCommandAsync in a handler reports a warning. It sends a command over the same
    /// connection a module command does, so reaching the command through the executor rather than
    /// through a module is a spelling difference, not a different hazard.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithExecuteCommandAsync_ReportsWarning()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await {|#0:driver.ExecuteCommandAsync(new StatusCommandParameters())|};
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("ExecuteCommandAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a command on a custom module whose name does not end in "Module" is reported: any type deriving from the library's Module base class is a module.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithCommandOnModuleWithoutModuleSuffix_ReportsWarning()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class GoogleCdp : Module
                {
                    public GoogleCdp(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "goog:cdp";
                    public Task<int> SendAsync() => Task.FromResult(1);
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, GoogleCdp cdp)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await {|#0:cdp.SendAsync()|};
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SendAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// Tests that a method-group handler declared in another file is still walked, and that the module
    /// command found there is reported at the AddObserver argument in the file being analyzed rather
    /// than inside the other file.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MethodGroupHandlerDeclaredInAnotherFile_ReportsAtAddObserverArgument()
    {
        string registrationSource = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Handlers.Driver = driver;
                        var observer = driver.Log.OnEntryAdded.AddObserver({|#0:Handlers.OnEntry|});
                    }
                }
            }
            """;

        string handlerSource = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public static class Handlers
                {
                    public static BiDiDriver Driver { get; set; } = null!;

                    public static async Task OnEntry(EntryAddedEventArgs args)
                    {
                        await Driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new();
        testState.TestState.Sources.Add(("/0/Registration.cs", registrationSource));
        testState.TestState.Sources.Add(("/0/Handlers.cs", handlerSource));
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a method-group handler declared in another file is reported once for each module command it names,
    /// however often it issues one: every report sits at the same AddObserver argument, so a repeat would be an
    /// identical diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MethodGroupHandlerDeclaredInAnotherFile_RepeatedCommand_ReportsOncePerCommandName()
    {
        string registrationSource = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Handlers.Driver = driver;
                        var observer = driver.Log.OnEntryAdded.AddObserver({|#0:Handlers.OnEntry|});
                    }
                }
            }
            """;

        string handlerSource = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public static class Handlers
                {
                    public static BiDiDriver Driver { get; set; } = null!;

                    public static async Task OnEntry(EntryAddedEventArgs args)
                    {
                        await Driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        await Driver.BrowsingContext.GetTreeAsync(new GetTreeCommandParameters());
                        await Driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.org"));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new();
        testState.TestState.Sources.Add(("/0/Registration.cs", registrationSource));
        testState.TestState.Sources.Add(("/0/Handlers.cs", handlerSource));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("NavigateAsync"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("GetTreeAsync"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that, with the option present, a command is reported when some path reaches it without an await: the only
    /// earlier await sits in a part of a statement or expression that may be skipped.
    /// </summary>
    /// <param name="statements">The handler's statements, with the reported command marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (flag) { await Task.Yield(); } await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("if (flag) { } else { await Task.Yield(); } await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("int n = flag ? await NumberAsync() : 0; await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("switch (count) { case 1: await Task.Yield(); break; } await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("int n = count switch { 1 => await NumberAsync(), _ => 0 }; await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("bool b = flag && await FlagAsync(); await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("bool b = flag || await FlagAsync(); await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("object? o = value ?? await ValueAsync(); await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("value ??= await ValueAsync(); await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("value?.Equals(await ValueAsync()); await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("while (flag) { await Task.Yield(); } await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("for (int i = 0; i < count; i++) { await Task.Yield(); } await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("for (int i = 0; i < count; i += await NumberAsync()) { } await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("foreach (int i in numbers) { await Task.Yield(); } await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("try { await Task.Yield(); } catch (Exception) { } await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("try { } catch (Exception) { await Task.Yield(); } await {|#0:context.GetTreeAsync(parameters)|};")]
    [InlineData("try { await Task.Yield(); } finally { await {|#0:context.GetTreeAsync(parameters)|}; }")]
    [InlineData("await {|#0:context.GetTreeAsync(flag ? await ParametersAsync() : parameters)|};")]
    [InlineData("if (flag) { await Task.Yield(); } else { await {|#0:context.GetTreeAsync(parameters)|}; }")]
    public async Task EventHandler_AsyncLambda_WithOption_CommandAfterAwaitThatMayBeSkipped_ReportsWarning(string statements)
    {
        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = CreateYieldDominanceTestCode(statements),
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Module command 'GetTreeAsync' can be issued before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') so the command is issued from a continuation."));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that, with the option present, a command is not reported when every path to it runs an earlier await.
    /// </summary>
    /// <param name="statements">The handler's statements.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (await FlagAsync()) { await context.GetTreeAsync(parameters); }")]
    [InlineData("if (await FlagAsync()) { } await context.GetTreeAsync(parameters);")]
    [InlineData("if (flag) { await Task.Yield(); await context.GetTreeAsync(parameters); }")]
    [InlineData("int n = await FlagAsync() ? 1 : 0; await context.GetTreeAsync(parameters);")]
    [InlineData("switch (await NumberAsync()) { default: await context.GetTreeAsync(parameters); break; }")]
    [InlineData("int n = await NumberAsync() switch { _ => 0 }; await context.GetTreeAsync(parameters);")]
    [InlineData("bool b = await FlagAsync() && flag; await context.GetTreeAsync(parameters);")]
    [InlineData("int n = count + await NumberAsync(); await context.GetTreeAsync(parameters);")]
    [InlineData("value = await ValueAsync(); await context.GetTreeAsync(parameters);")]
    [InlineData("numbers[await NumberAsync()] = 1; await context.GetTreeAsync(parameters);")]
    [InlineData("(await ValueAsync())?.ToString(); await context.GetTreeAsync(parameters);")]
    [InlineData("while (await FlagAsync()) { } await context.GetTreeAsync(parameters);")]
    [InlineData("for (int i = await NumberAsync(); i < count; i++) { } await context.GetTreeAsync(parameters);")]
    [InlineData("foreach (int i in await NumbersAsync()) { } await context.GetTreeAsync(parameters);")]
    [InlineData("try { await Task.Yield(); } finally { } await context.GetTreeAsync(parameters);")]
    [InlineData("try { } finally { await Task.Yield(); } await context.GetTreeAsync(parameters);")]
    [InlineData("try { await Task.Yield(); await context.GetTreeAsync(parameters); } catch (Exception) { }")]
    [InlineData("do { await Task.Yield(); } while (flag); await context.GetTreeAsync(parameters);")]
    [InlineData("await foreach (int i in ItemsAsync()) { await context.GetTreeAsync(parameters); }")]
    [InlineData("await foreach (int i in ItemsAsync()) { } await context.GetTreeAsync(parameters);")]
    [InlineData("await context.GetTreeAsync(await ParametersAsync());")]
    public async Task EventHandler_AsyncLambda_WithOption_CommandAfterAwaitOnEveryPath_NoDiagnostic(string statements)
    {
        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = CreateYieldDominanceTestCode(statements),
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    private static string CreateYieldDominanceTestCode(string statements)
    {
        return $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private bool flag;
                    private int count;
                    private object? value;
                    private int[] numbers = new int[1];

                    public void TestMethod(BiDiDriver driver)
                    {
                        BrowsingContextModule context = driver.BrowsingContext;
                        GetTreeCommandParameters parameters = new();
                        var observer = driver.Log.OnEntryAdded.AddObserver(
                            async args =>
                            {
                                {{statements}}
                            },
                            ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }

                    private static Task<bool> FlagAsync() => Task.FromResult(true);

                    private static Task<int> NumberAsync() => Task.FromResult(1);

                    private static Task<int[]> NumbersAsync() => Task.FromResult(new int[1]);

                    private static Task<object?> ValueAsync() => Task.FromResult<object?>(null);

                    private static Task<GetTreeCommandParameters> ParametersAsync() => Task.FromResult(new GetTreeCommandParameters());

                    private static async IAsyncEnumerable<int> ItemsAsync()
                    {
                        await Task.Yield();
                        yield return 1;
                    }
                }
            }
            """;
    }

    /// <summary>
    /// Tests that a module command that is itself the first thing an async handler awaits is reported with the option present, because the command is issued before the handler yields.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithRunHandlerAsynchronously_CommandAwaitedFirst_ReportsBeforeFirstAwaitWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver driver = new BiDiDriver();

                    public void TestMethod()
                    {
                        var observer = this.driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await {|#0:this.driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Module command 'NavigateAsync' can be issued before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') so the command is issued from a continuation.");
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an async method group issuing a module command before its first await is reported with the option present.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncMethodGroup_WithRunHandlerAsynchronously_CommandBeforeFirstAwait_ReportsBeforeFirstAwaitWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver driver = new BiDiDriver();

                    public void TestMethod()
                    {
                        var observer = this.driver.Log.OnEntryAdded.AddObserver(this.HandleAsync, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }

                    private async Task HandleAsync(EntryAddedEventArgs args)
                    {
                        Task navigation = {|#0:this.driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
                        await Task.Yield();
                        await navigation;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Module command 'NavigateAsync' can be issued before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') so the command is issued from a continuation.");
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler bound to the Action&lt;T&gt; overload with RunHandlerAsynchronously is not reported,
    /// because the library queues the whole action to the thread pool, so the command is not issued on the
    /// dispatching thread.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_ActionLambda_WithRunHandlerAsynchronously_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com")).Wait();
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a partial method passed as a handler is analyzed through its implementation.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_PartialMethodGroup_WithModuleCommand_ReportsWarning()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public partial class TestClass
                {
                    private BiDiDriver driver = new BiDiDriver();

                    private partial Task HandleEntryAsync(EntryAddedEventArgs args);

                    public void TestMethod()
                    {
                        var observer = this.driver.Log.OnEntryAdded.AddObserver(HandleEntryAsync);
                    }
                }

                public partial class TestClass
                {
                    private async partial Task HandleEntryAsync(EntryAddedEventArgs args)
                    {
                        await {|#0:this.driver.Session.StatusAsync()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("StatusAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler held in a delegate-typed local initialized with a lambda is analyzed through that
    /// lambda.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_DelegateLocalInitializedWithLambda_WithModuleCommand_ReportsWarning()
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
                    public void TestMethod(BiDiDriver driver)
                    {
                        Func<EntryAddedEventArgs, Task> handler = async args => await {|#0:driver.Session.StatusAsync()|};
                        var observer = driver.Log.OnEntryAdded.AddObserver(handler);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("StatusAsync");

        RealAssemblyAnalyzerTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ConsumerModuleTypeOrAddObserverOverload_ReportsNothing()
    {
        // A consumer's own Module base class in a namespace under WebDriverBiDi is not the library's, and a consumer's
        // AddObserver extension overload that offloads its handler is not the library's AddObserver.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace WebDriverBiDi.Contrib
            {
                public abstract class Module
                {
                }

                public class ReportModule : Module
                {
                    public Task<int> BuildAsync() => Task.FromResult(1);
                }

                public static class ObservableEventExtensions
                {
                    public static EventObserver<T> AddObserver<T>(this ObservableEvent<T> observableEvent, Func<T, Task> handler, bool offload)
                        where T : WebDriverBiDiEventArgs
                    {
                        return observableEvent.AddObserver(args => offload ? Task.Run(() => handler(args)) : handler(args));
                    }
                }

                public class TestClass
                {
                    private readonly ReportModule report = new();

                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(async e =>
                        {
                            int built = await this.report.BuildAsync();
                        });

                        driver.Log.OnEntryAdded.AddObserver(async e =>
                        {
                            await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("context", "https://example.com"));
                        }, offload: true);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(testCode);
    }

    [Fact]
    public async Task AddDataCollector_WithoutFilter_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        using EventDataCollector<EntryAddedEventArgs> collector = driver.Log.OnEntryAdded.AddDataCollector();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a handler is analyzed when AddObserver is reached through a conditional access, and when the handler
    /// is written under a cast or in parentheses.
    /// </summary>
    /// <param name="registration">The registration, with the reported command marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("maybe?.AddObserver(async e => { await {|#0:driver.BrowsingContext.GetTreeAsync(new GetTreeCommandParameters())|}; })")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver((Func<EntryAddedEventArgs, Task>)(async e => { await {|#0:driver.BrowsingContext.GetTreeAsync(new GetTreeCommandParameters())|}; }))")]
    public async Task ConditionalReceiverOrWrappedHandler_ReportsWarning(string registration)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private static readonly object Gate = new object();

                    public void TestMethod(BiDiDriver driver, ObservableEvent<EntryAddedEventArgs>? maybe)
                    {
                        var observer = {{registration}};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("GetTreeAsync"));
    }

    /// <summary>
    /// Tests that a command is not reported in a handler of a log message or of a report that an event handler failed,
    /// as the library calls those handlers in the background.
    /// </summary>
    /// <param name="registration">The registration.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver.OnLogMessage.AddObserver(async e => { await driver.Session.StatusAsync(); })")]
    [InlineData("driver.OnEventHandlerErrorOccurred.AddObserver(async e => { await driver.Session.StatusAsync(); })")]
    [InlineData("transport.OnLogMessage.AddObserver(e => driver.Session.StatusAsync(), ObservableEventHandlerOptions.RunHandlerAsynchronously)")]
    [InlineData("connection.OnLogMessage.AddObserver(async e => { await driver.Session.StatusAsync(); })")]
    [InlineData("driver.OnLogMessage.AddDataCollector(e => driver.Session.StatusAsync() != null)")]
    public async Task DiagnosticEventHandler_WithModuleCommand_NoDiagnostic(string registration)
    {
        string testCode = $$"""
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, Transport transport, Connection connection)
                    {
                        var observer = {{registration}};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that an invocation that names no method, such as a call of a delegate a cast yields, is passed over.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InvocationThatNamesNoMethod_NoDiagnostic()
    {
        string testCode = """
            using System;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        ((Action)(() => { }))();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a handler registered more than once is reported once, and that a registration judged by another rule
    /// text still gets its own report.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task HandlerRegisteredTwice_ReportsEachProblemOnce()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new BiDiDriver();

                    public void TestMethod(BiDiDriver second)
                    {
                        this.driver.Log.OnEntryAdded.AddObserver(HandleEntry);
                        second.Log.OnEntryAdded.AddObserver(this.HandleEntry);
                        second.Log.OnEntryAdded.AddObserver(this.HandleEntryAsync);
                        second.Log.OnEntryAdded.AddObserver(this.HandleEntryAsync, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }

                    private void HandleEntry(EntryAddedEventArgs e)
                    {
                        {|#0:BAD|};
                    }

                    private Task HandleEntryAsync(EntryAddedEventArgs e)
                    {
                        {|#1:BAD|};
                        return Task.CompletedTask;
                    }
                }
            }
            """.Replace("BAD", "this.driver.BrowsingContext.GetTreeAsync()", StringComparison.Ordinal);

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithArguments("GetTreeAsync");
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(testCode, expected.WithLocation(0), expected.WithLocation(1), expected.WithLocation(1));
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
                        await Task.Yield();
                        driver.Log.OnEntryAdded.AddObserver(args => { driver.ExecuteCommandAsync<string>(new StatusCommandParameters(), 1).GetAwaiter().GetResult(); });
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a handler written as a delegate construction is read as the lambda it holds.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(new Func<EntryAddedEventArgs, Task>(e => {|#0:driver.Session.StatusAsync()|}));")]
    public async Task HandlerWrittenAsDelegateConstruction_ReportsWarning(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                private readonly object gate = new();

                public void TestMethod(BiDiDriver driver)
                {
                    {{statement}}
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("StatusAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a handler declared in a referenced project, whose body this compilation cannot analyze, is not
    /// reported even though it sends a command.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task HandlerDeclaredInReferencedProject_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver)
                {
                    driver.Log.OnEntryAdded.AddObserver(SharedHandlers.OnEntryAdded);
                }
            }
            """;

        string referencedProjectCode = """
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            public static class SharedHandlers
            {
                public static BiDiDriver Driver { get; } = new();

                public static void OnEntryAdded(EntryAddedEventArgs e)
                {
                    Driver.Session.StatusAsync().GetAwaiter().GetResult();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerWithReferencedProjectAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(testCode, referencedProjectCode);
    }

    /// <summary>
    /// Tests that code in a LINQ query, which runs when the query is enumerated, is not judged where it is written.
    /// </summary>
    /// <param name="statements">The statements under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("IEnumerable<Task> commands = from url in urls select (Task)driver.Session.StatusAsync();")]
    [InlineData("IEnumerable<string> ready = from url in urls let status = driver.Session.StatusAsync() where status.IsCompleted select url;")]
    public async Task CommandInQuery_NoDiagnostic(string statements)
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
                public async Task TestMethod(BiDiDriver driver, string[] urls)
                {
                    driver.Log.OnEntryAdded.AddObserver(e =>
                    {
                        {{statements}}
                    });
                    await Task.Yield();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(testCode);
    }
}
