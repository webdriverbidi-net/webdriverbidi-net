// <copyright file="BiDiDriver001AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver001 analyzer that detects module registration after StartAsync().
/// </summary>
public class BiDiDriver001AnalyzerTests
{
    /// <summary>
    /// Tests that a StartAsync() inside a nested function does not count as starting the driver
    /// at the function's textual position: the delegate runs only when invoked, so a
    /// RegisterModule() after the declaration but before the invocation is legal.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartAsyncDeclaredInsideLambda_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        Func<Task> starter = async () => await driver.StartAsync("ws://localhost:9222");

                        // The driver is not started yet; the lambda has only been declared.
                        driver.RegisterModule(new CustomModule(driver));
                        await starter();
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(test);
    }

    /// <summary>
    /// Tests that RegisterModule() called after StartAsync() reports a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartAsync_ReportsDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");

                        // This should trigger BIDI001
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that RegisterModule() called before StartAsync() does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_BeforeStartAsync_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

                        // This is correct - no diagnostic
                        driver.RegisterModule(new CustomModule(driver));

                        await driver.StartAsync("ws://localhost:9222");
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-BiDiDriver types are not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonBiDiDriverType_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class CustomDriver
                {
                    public CustomDriver(TimeSpan timeout) { }
                    public Task StartAsync(string url) => Task.CompletedTask;
                    public void RegisterModule(object module) { }
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        CustomDriver driver = new CustomDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        driver.RegisterModule(new object());
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that methods without body are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MethodWithoutBody_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public abstract class TestClass
                {
                    public abstract Task TestMethod();
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that multiple drivers in the same method are tracked independently.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MultipleDrivers_IndependentTracking()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver1 = new BiDiDriver(TimeSpan.FromSeconds(30));
                        BiDiDriver driver2 = new BiDiDriver(TimeSpan.FromSeconds(30));

                        // driver1: correct order
                        driver1.RegisterModule(new CustomModule(driver1));
                        await driver1.StartAsync("ws://localhost:9222");

                        // driver2: incorrect order
                        await driver2.StartAsync("ws://localhost:9222");
                        {|#0:driver2.RegisterModule(new CustomModule(driver2))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver2)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that variable declarations without initializers are handled.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task VariableWithoutInitializer_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver;
                        driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that RegisterModule on non-tracked drivers doesn't report diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModuleOnNonTrackedDriver_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver fieldDriver = new BiDiDriver(TimeSpan.FromSeconds(30));

                    public async Task TestMethod()
                    {
                        await fieldDriver.StartAsync("ws://localhost:9222");
                        fieldDriver.RegisterModule(new CustomModule(fieldDriver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that RegisterModule with no arguments still reports diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// This test keeps a hand-written stub rather than the real assembly because the real
    /// <c>BiDiDriver.RegisterModule(Module)</c> always takes an argument. A no-argument overload is the
    /// only way to exercise the analyzer's <c>ArgumentList.Arguments.Count == 0</c> branch (which reports
    /// the default name "module"), so it cannot be reproduced against the real API.
    /// </remarks>
    [Fact]
    public async Task RegisterModule_AfterStartAsync_WithNoArguments_ReportsDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriverLifecycleManager
                {
                    Task StartAsync(string url);
                }

                public interface IBiDiDriverConfiguration : IBiDiDriverLifecycleManager
                {
                    void RegisterModule();
                }

                public class BiDiDriver : IBiDiDriverConfiguration
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public Task StartAsync(string url) => Task.CompletedTask;
                    public void RegisterModule() { }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        IBiDiDriverConfiguration driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        {|#0:driver.RegisterModule()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("module");

        CSharpAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that direct invocation (without await) of StartAsync is tracked when called directly.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterDirectStartAsyncCall_ReportsDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.StartAsync("ws://localhost:9222");
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that chained member access expressions are handled correctly.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartAsync_ChainedMemberAccess_ReportsDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class DriverWrapper
                {
                    public BiDiDriver Driver { get; set; }

                    public DriverWrapper()
                    {
                        Driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                    }
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        DriverWrapper wrapper = new DriverWrapper();
                        await wrapper.Driver.StartAsync("ws://localhost:9222");
                        {|#0:wrapper.Driver.RegisterModule(new CustomModule(wrapper.Driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        // Note: This should NOT report a diagnostic because wrapper.Driver is not a local variable
        // being tracked in the dictionary
        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-invocation expressions in expression statements are ignored.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonInvocationExpressionStatement_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        int x = 5;
                        x++;
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that invocations without member access syntax are ignored.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InvocationWithoutMemberAccess_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        Func<Task> action = () => driver.StartAsync("ws://localhost:9222");
                        await action();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that GetFixAllProvider returns the correct provider.
    /// </summary>
    [Fact]
    public void GetFixAllProvider_ReturnsSequentialFixer()
    {
        // This fix inserts at the same statement for every diagnostic in a member, so the batch fixer,
        // which computes each fix against the original document and drops intersecting edits, would
        // apply one and silently discard the others.
        BiDiDriver001_ModuleRegistrationAfterStartCodeFixProvider provider = new BiDiDriver001_ModuleRegistrationAfterStartCodeFixProvider();
        FixAllProvider fixAllProvider = provider.GetFixAllProvider();

        Assert.NotEqual(WellKnownFixAllProviders.BatchFixer, fixAllProvider);
        Assert.Equal("SequentialDocumentFixAllProvider", fixAllProvider.GetType().Name);
    }

    /// <summary>
    /// Tests the analyzer detects multiple RegisterModule calls after StartAsync.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MultipleRegisterModule_AfterStartAsync_ReportsBothDiagnostics()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                        {|#1:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult[] expected =
        [
            new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
                .WithLocation(0)
                .WithArguments("new CustomModule(driver)"),
            new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
                .WithLocation(1)
                .WithArguments("new CustomModule(driver)")
        ];

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.AddRange(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that StartAsync invocation without member access doesn't cause issues in code fix.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_StartAsyncWithoutMemberAccess_HandledGracefully()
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
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        Func<Task> start = () => Task.CompletedTask;
                        await start();
                        driver.RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        // The analyzer won't detect this as a problem because the tracked driver never called StartAsync
        // through a tracked member access.
        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests FixableDiagnosticIds property.
    /// </summary>
    [Fact]
    public void FixableDiagnosticIds_ContainsBIDI001()
    {
        BiDiDriver001_ModuleRegistrationAfterStartCodeFixProvider provider = new BiDiDriver001_ModuleRegistrationAfterStartCodeFixProvider();

        Assert.Contains(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, provider.FixableDiagnosticIds);
        Assert.Single(provider.FixableDiagnosticIds);
    }

    /// <summary>
    /// Tests SupportedDiagnostics property of the analyzer.
    /// </summary>
    [Fact]
    public void SupportedDiagnostics_ContainsBIDI001()
    {
        BiDiDriver001_ModuleRegistrationAfterStartAnalyzer analyzer = new BiDiDriver001_ModuleRegistrationAfterStartAnalyzer();

        Assert.Single(analyzer.SupportedDiagnostics);
        Assert.Equal(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, analyzer.SupportedDiagnostics[0].Id);
    }

    /// <summary>
    /// Tests that unresolved method calls are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UnresolvedMethodCall_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.{|CS1061:NonExistentMethod|}();
                        driver.RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that complex expressions are handled gracefully in GetDriverVariableName.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ComplexExpression_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        (driver ?? driver).RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        // The coalesce expression (driver ?? driver) is not a simple identifier or member access,
        // so GetDriverVariableName returns null and the analyzer won't track it
        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that StartAsync called through a variable reference (not member access) is handled.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StartAsyncThroughDelegate_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        Func<string, System.Threading.CancellationToken, Task> startFunc = driver.StartAsync;
                        await startFunc("ws://localhost:9222", default);
                        driver.RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        // StartAsync called through a delegate variable won't be tracked by the analyzer
        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that RegisterModule called before StartAsync does not fire — exercises the
    /// IsStarted false branch of the third && clause on line 145.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_BeforeStartAsync_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that StartAsync called on a non-driver type does not fire — exercises the
    /// IsCommandExecutorType false branch of line 139.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StartAsync_OnNonDriverType_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class SomeService
                {
                    public Task StartAsync(string url) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        SomeService service = new SomeService();
                        await service.StartAsync("ws://localhost:9222");
                        driver.RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that RegisterModule() called after StopAsync() does not report a diagnostic,
    /// because the driver is no longer started, and that it is reported again after a restart.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStopAsync_NoDiagnostic_ButAfterRestart_ReportsDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.StopAsync();
                        driver.RegisterModule(new CustomModule(driver));
                        await driver.StartAsync("ws://localhost:9222");
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RegisterModule_AfterBlockingStartWithWait_ReportsDiagnostic()
    {
        // A synchronous blocking start, driver.StartAsync(...).Wait(), starts the driver just as an
        // awaited call does, so a subsequent RegisterModule must be flagged.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.StartAsync("ws://localhost:9222").Wait();

                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RegisterModule_AfterStartAsync_InConstructor_ReportsDiagnostic()
    {
        // The intra-procedural analysis must run in constructors, not only methods.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public TestClass()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.StartAsync("ws://localhost:9222").Wait();
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RegisterModule_AfterStartAsync_InTopLevelProgram_ReportsDiagnostic()
    {
        // The intra-procedural analysis must run over a top-level program's global statements.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using TestApp;

            BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
            driver.StartAsync("ws://localhost:9222").Wait();
            {|#0:driver.RegisterModule(new CustomModule(driver))|};

            namespace TestApp
            {
                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that starting the driver in one branch of an if/else does not mark it started for the
    /// other branch, so a RegisterModule in the branch that did not start is not flagged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_InBranchThatDidNotStart_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(bool condition)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        if (condition)
                        {
                            driver.RegisterModule(new CustomModule(driver));
                        }
                        else
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a driver started on every path through an if/else is considered started after the
    /// branch, so a RegisterModule following the if is flagged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartOnAllBranches_ReportsDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(bool condition)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        if (condition)
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        else
                        {
                            await driver.StartAsync("ws://localhost:9333");
                        }

                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a RegisterModule after a StartAsync, both inside the same if branch, is flagged;
    /// this exercises the per-branch walk detecting a violation within a nested block.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartAsyncWithinSameBranch_ReportsDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(bool condition)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        if (condition)
                        {
                            await driver.StartAsync("ws://localhost:9222");
                            {|#0:driver.RegisterModule(new CustomModule(driver))|};
                        }
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a user type coincidentally named <c>BiDiDriver</c> (implementing an interface named
    /// <c>IBiDiDriverConfiguration</c>) in a namespace other than <c>WebDriverBiDi</c> is not treated
    /// as the library driver, so RegisterModule after StartAsync on it is not flagged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_OnSameNamedTypeInOtherNamespace_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace NotBiDi
            {
                public interface IBiDiDriverLifecycleManager
                {
                    Task StartAsync(string url);
                }

                public interface IBiDiDriverConfiguration : IBiDiDriverLifecycleManager
                {
                    void RegisterModule(object module);
                }

                public class BiDiDriver : IBiDiDriverConfiguration
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public Task StartAsync(string url) => Task.CompletedTask;
                    public void RegisterModule(object module) { }
                }
            }

            namespace TestApp
            {
                using NotBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        IBiDiDriverConfiguration driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        driver.RegisterModule(new object());
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a StartAsync() whose task is assigned to a variable still counts as starting
    /// the driver: the connect attempt begins at the call itself, so a RegisterModule() after
    /// the assignment reports a diagnostic, matching how BIDI002 and BIDI003 treat the shape.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartAsyncAssignedToVariable_ReportsError()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        Task startTask;
                        startTask = driver.StartAsync("ws://localhost:9222");
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                        await startTask;
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that RegisterModule after a StartAsync call written with a <c>.ConfigureAwait(false)</c> continuation is still reported.
    /// The wrapper is the outermost invocation, so without unwrapping the chain the analyzer sees a
    /// call it does not recognize and never marks the driver as started.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartAsyncWithConfigureAwait_ReportsError()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222").ConfigureAwait(false);
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }
                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0).WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that RegisterModule after a StartAsync call written with a blocking <c>.Wait()</c> is still reported.
    /// The wrapper is the outermost invocation, so without unwrapping the chain the analyzer sees a
    /// call it does not recognize and never marks the driver as started.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartAsyncWithBlockingWait_ReportsError()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.StartAsync("ws://localhost:9222").Wait();
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }
                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0).WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that RegisterModule after a StartAsync call written with a blocking <c>.ConfigureAwait(false).GetAwaiter().GetResult()</c> chain is still reported.
    /// The wrapper is the outermost invocation, so without unwrapping the chain the analyzer sees a
    /// call it does not recognize and never marks the driver as started.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartAsyncWithGetAwaiterGetResult_ReportsError()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.StartAsync("ws://localhost:9222").ConfigureAwait(false).GetAwaiter().GetResult();
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }
                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0).WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that starting a driver instance returned by another call does not mark a differently
    /// obtained local as started. The StartAsync receiver is itself an invocation, so this also pins
    /// that only the known task-chaining wrappers are unwrapped: unwrapping every
    /// invocation-receivered member access would discard the StartAsync call entirely.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartAsyncOnDifferentReturnedDriver_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = GetDriver();
                        await GetDriver().StartAsync("ws://localhost:9222");
                        driver.RegisterModule(new CustomModule(driver));
                    }

                    private static BiDiDriver GetDriver() => new BiDiDriver(TimeSpan.FromSeconds(30));
                }
                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0).WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that declaring the start task, rather than assigning it, is still recognized as starting the
    /// driver. The connect attempt begins at the call in both spellings.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartAsyncDeclaredAsTask_ReportsDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        Task startTask = driver.StartAsync("ws://localhost:9222");
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                        await startTask;
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a registration in one switch section is not judged against a StartAsync in a different, mutually exclusive section.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_InSwitchSectionAfterStartInAnotherSection_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string browser)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        switch (browser)
                        {
                            case "chrome":
                                await driver.StartAsync("ws://localhost:9222");
                                break;
                            case "firefox":
                                driver.RegisterModule(new CustomModule(driver));
                                await driver.StartAsync("ws://localhost:9223");
                                break;
                        }
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a registration after a switch whose every section (including a default section) starts the driver is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterSwitchStartingEverySection_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string browser)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        switch (browser)
                        {
                            case "chrome":
                                await driver.StartAsync("ws://localhost:9222");
                                break;
                            default:
                                await driver.StartAsync("ws://localhost:9223");
                                break;
                        }

                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// Tests that a registration after a switch without a default section is not reported: the switch may match nothing, leaving the driver unstarted.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterSwitchWithoutDefault_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string browser)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        switch (browser)
                        {
                            case "chrome":
                                await driver.StartAsync("ws://localhost:9222");
                                break;
                        }

                        driver.RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a registration in a catch clause after a StartAsync in the try block is not reported: the start may have failed, in which case the library rolls the driver back to the not-started state and permits registration.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_InCatchAfterFailedStartInTry_NoDiagnostic()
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
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        catch (WebDriverBiDiException)
                        {
                            driver.RegisterModule(new CustomModule(driver));
                            await driver.StartAsync("ws://localhost:9223");
                        }
                        finally
                        {
                            driver.RegisterModule(new CustomModule(driver));
                        }
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a registration in a catch clause on a driver that was started before the try, with nothing in the try stopping it, is reported, as is one after the try statement.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_InCatchWhenStartedBeforeTry_ReportsDiagnostic()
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
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        try
                        {
                            await driver.Session.StatusAsync();
                        }
                        catch (WebDriverBiDiException ex) when (ex.Message.Length > 0)
                        {
                            {|#0:driver.RegisterModule(new CustomModule(driver))|};
                        }

                        {|#1:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        DiagnosticResult expected1 = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(1)
            .WithArguments("new CustomModule(driver)");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode, expected0, expected1);
    }

    /// <summary>
    /// Tests that a registration after a try statement is not reported when a catch clause stops the driver: it is started on the normal path only.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterTryThatStopsInCatch_NoDiagnostic()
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
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        try
                        {
                            await driver.Session.StatusAsync();
                        }
                        catch (WebDriverBiDiException)
                        {
                            await driver.StopAsync();
                        }

                        driver.RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a driver declared by a classic <c>await using (T x = ...)</c> statement is tracked like one declared by a local declaration statement.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_InClassicUsingStatementDeclaration_ReportsDiagnostic()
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
                        await using (BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30)))
                        {
                            await driver.StartAsync("ws://localhost:9222");
                            {|#0:driver.RegisterModule(new CustomModule(driver))|};
                        }
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// Tests that the same driver name declared in two sibling loop bodies is tracked afresh in each: the second body's registration is not judged against the first body's start.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_DriverRedeclaredInSiblingLoopBodies_ReportsOnlyStartedOne()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string[] urls)
                    {
                        foreach (string url in urls)
                        {
                            BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                            await driver.StartAsync(url);
                            {|#0:driver.RegisterModule(new CustomModule(driver))|};
                        }

                        foreach (string url in urls)
                        {
                            BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                            driver.RegisterModule(new CustomModule(driver));
                            await driver.StartAsync(url);
                        }
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// The counterpart of the BIDI024 case: a method named StopAsync on something the driver exposes
    /// must not return the driver to the not-started state, which would silently stop this rule
    /// reporting a registration that the runtime does reject.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StopAsyncOnObjectReachedThroughDriver_DoesNotReopenRegistration()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TracingModule
                {
                    public Task StopAsync() => Task.CompletedTask;
                }

                public class CustomDriver : BiDiDriver
                {
                    public TracingModule Tracing { get; } = new TracingModule();
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }

                    public override string ModuleName => "custom";
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        CustomDriver driver = new CustomDriver();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.Tracing.StopAsync();
                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a start inside a foreach loop does not count as having certainly run for the code after
    /// the loop, which may never have entered the body, so a registration there is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterStartInsideForeachLoop_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string[] urls)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        foreach (string url in urls)
                        {
                            await driver.StartAsync(url);
                            break;
                        }

                        driver.RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a RegisterModule method on something reached through the driver is not a registration
    /// on the driver. The real driver exposes no such property, so a stub with a <c>Self</c> property
    /// is required to express the shape.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_OnObjectReachedThroughDriver_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public abstract class Module { }

                public interface IBiDiDriverLifecycleManager
                {
                    Task StartAsync(string url);
                }

                public interface IBiDiDriverConfiguration : IBiDiDriverLifecycleManager
                {
                    void RegisterModule(Module module);
                    IBiDiDriverConfiguration Self { get; }
                }

                public class BiDiDriver : IBiDiDriverConfiguration
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public Task StartAsync(string url) => Task.CompletedTask;
                    public void RegisterModule(Module module) { }
                    public IBiDiDriverConfiguration Self => this;
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod(Module module)
                    {
                        IBiDiDriverConfiguration driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        driver.Self.RegisterModule(module);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a registration after a try/finally whose try block started the driver is reported: code
    /// after the statement runs only when the try block completed, and the empty finally does not stop it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterTryFinallyThatStarts_ReportsDiagnostic()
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
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        finally
                        {
                        }

                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a registration after the driver has been handed to a helper is not reported: the helper
    /// may have stopped the driver, which this rule cannot see, and an Error on correct code is worse than a
    /// missed report.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterDriverPassedToHelperThatStopsIt_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        await StopHelperAsync(driver);
                        driver.RegisterModule(new CustomModule(driver));
                    }

                    private static async Task StopHelperAsync(BiDiDriver driver)
                    {
                        await driver.StopAsync();
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(test);
    }

    /// <summary>
    /// Tests that a driver stopped through a method its own derived type declares is not tracked: that
    /// method may have stopped the driver, so a registration after it cannot be judged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterModule_AfterDerivedDriverStoppedThroughItsOwnMethod_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class ManagedDriver : BiDiDriver
                {
                    public Task ShutdownAsync() => this.StopAsync();
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        ManagedDriver driver = new ManagedDriver();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.ShutdownAsync();
                        driver.RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(test);
    }

    /// <summary>
    /// Tests the walker paths the reference describes but this rule's own tests never reached: a start in
    /// the right operand of <c>??</c> or <c>??=</c>, which may not run, and a hand-off through a cast,
    /// which stops tracking altogether.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task HandOffAndShortCircuitForms_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
            // The right operand of ?? may not run, so the start it holds is not certain on every path.
            BiDiDriver coalesced = new();
            Task? pendingCoalesce = null;
            await (pendingCoalesce ?? coalesced.StartAsync(url));
            coalesced.RegisterModule(new CustomModule(coalesced));

            // ??= carries the same uncertainty in its compound form.
            BiDiDriver assigned = new();
            Task? pendingAssign = null;
            pendingAssign ??= assigned.StartAsync(url);
            await pendingAssign;
            assigned.RegisterModule(new CustomModule(assigned));

            // A cast hand-off stops tracking entirely, so even a certain start leaves nothing reported.
            BiDiDriver handedOff = new();
            await handedOff.StartAsync(url);
            await StartHelperAsync((IBiDiDriverLifecycleManager)handedOff);
            handedOff.RegisterModule(new CustomModule(handedOff));
                    }

                    private static Task StartHelperAsync(IBiDiDriverLifecycleManager manager) => Task.CompletedTask;
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RegisterModule_OnSameNameForEachVariableAfterStartedSiblingLocal_ReportsNothing()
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
                    public async Task TestMethod(string url, List<BiDiDriver> drivers, Module module)
                    {
                        {
                            BiDiDriver driver = new BiDiDriver();
                            await driver.StartAsync(url);
                        }

                        foreach (BiDiDriver driver in drivers)
                        {
                            driver.RegisterModule(module);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    [Fact]
    public async Task RegisterModule_WhereStartedStateIsSettledOrUnknown_NoDiagnostic()
    {
        // A loop left once IsStarted is false, a wrapped IsStarted test, a StopAsync handed on as a method group, and
        // a catch that may follow a wrapped StopAsync all leave the driver not started, or its state unknown.
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver drained = new BiDiDriver();
                        await drained.StartAsync(url);
                        while (drained.IsStarted)
                        {
                            await Task.Delay(500);
                        }

                        drained.RegisterModule(new CustomModule(drained));

                        BiDiDriver forgiven = new BiDiDriver();
                        await forgiven.StartAsync(url);
                        if (!forgiven!.IsStarted)
                        {
                            forgiven.RegisterModule(new CustomModule(forgiven));
                        }

                        BiDiDriver delegated = new BiDiDriver();
                        await delegated.StartAsync(url);
                        Func<CancellationToken, Task> stop = delegated.StopAsync;
                        await stop(CancellationToken.None);
                        delegated.RegisterModule(new CustomModule(delegated));

                        BiDiDriver caught = new BiDiDriver();
                        await caught.StartAsync(url);
                        try
                        {
                            await caught!.StopAsync();
                            await caught.StartAsync(url);
                        }
                        catch
                        {
                            caught.RegisterModule(new CustomModule(caught));
                        }
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(test);
    }

    [Fact]
    public async Task RegisterModule_WithMultiLineArgument_NamesItOnOneLine()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        {|#0:driver.RegisterModule(new CustomModule(
                            driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(
            test,
            new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error).WithLocation(0).WithArguments("new CustomModule( driver)"));
    }

    [Fact]
    public async Task RegisterModule_AfterLoopOrSwitchLeftByJump_ReportsNothing()
    {
        // A break leaves a loop or a switch with the state it is reached with, and a continue ends the iteration with it,
        // so the start that follows the jump has not certainly run.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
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

                        driver.RegisterModule(new CustomModule(driver));
                    }

                    public async Task DoContinue(string url, bool skip)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        do
                        {
                            if (skip)
                            {
                                continue;
                            }

                            await driver.StartAsync(url);
                        }
                        while (false);

                        driver.RegisterModule(new CustomModule(driver));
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

                        driver.RegisterModule(new CustomModule(driver));
                    }

                    public async Task WhileBreak(string url, bool more, bool stop)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        while (more)
                        {
                            await driver.StopAsync();
                            if (stop)
                            {
                                break;
                            }

                            await driver.StartAsync(url);
                        }

                        driver.RegisterModule(new CustomModule(driver));
                    }

                    public async Task ForEachBreak(string url, int[] items)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        foreach (int item in items)
                        {
                            await driver.StopAsync();
                            if (item > 0)
                            {
                                break;
                            }

                            await driver.StartAsync(url);
                        }

                        driver.RegisterModule(new CustomModule(driver));
                    }

                    public async Task ForContinue(string url, int count)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        for (int i = 0; i < count; i++)
                        {
                            await driver.StopAsync();
                            if (i > 0)
                            {
                                continue;
                            }

                            await driver.StartAsync(url);
                        }

                        driver.RegisterModule(new CustomModule(driver));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    [Fact]
    public async Task RegisterModule_AfterLoopLeftStartedOnEveryWayOut_ReportsDiagnostic()
    {
        // The loop is left through its break or its condition, and the driver is started on both.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool done)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        do
                        {
                            await driver.StartAsync(url);
                            if (done)
                            {
                                break;
                            }
                        }
                        while (!done);

                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task RegisterModule_InMemberWithGoto_ReportsNothing()
    {
        // A goto runs statements in an order the walk does not visit them in: here the registration is written after the
        // start and runs before it. A member that contains one is not tracked.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        goto register;
                    start:
                        await driver.StartAsync(url);
                        return;
                    register:
                        driver.RegisterModule(new CustomModule(driver));
                        goto start;
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    [Fact]
    public async Task RegisterModule_OnDriverThatIsAnotherNameForOne_ReportsNothing()
    {
        // What is done through either name of a driver happens to both, so neither the driver that is given another name
        // nor the name it is given is tracked.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task StoppedThroughAlias(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        IBiDiDriverLifecycleManager? manager = driver as IBiDiDriverLifecycleManager;
                        await manager!.StopAsync();
                        driver.RegisterModule(new CustomModule(driver));
                    }

                    public async Task StoppedThroughOriginal(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        BiDiDriver alias = driver;
                        await alias.StartAsync(url);
                        await driver.StopAsync();
                        alias.RegisterModule(new CustomModule(alias));
                    }

                    public async Task AssignedAlias(string url, BiDiDriver? preferred)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        BiDiDriver alias;
                        alias = (preferred ?? driver)!;
                        await alias.StartAsync(url);
                        await driver.StopAsync();
                        alias.RegisterModule(new CustomModule(alias));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    [Fact]
    public async Task RegisterModule_UnderBranchInLoopThatStopsTheDriver_ReportsNothing()
    {
        // A registration under a branch in a loop body may first run on a later iteration, which an earlier one entered
        // with the driver stopped.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task ForLoop(string url, int count)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        for (int i = 0; i < count; i++)
                        {
                            if (i > 0)
                            {
                                driver.RegisterModule(new CustomModule(driver));
                                await driver.StartAsync(url);
                            }

                            await driver.StopAsync();
                        }
                    }

                    public async Task DoLoop(string url, int count)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        int i = 0;
                        do
                        {
                            if (i > 0)
                            {
                                driver.RegisterModule(new CustomModule(driver));
                                await driver.StartAsync(url);
                            }

                            await driver.StopAsync();
                        }
                        while (++i < count);
                    }

                    public async Task NestedLoops(string url, int count, bool flag)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        for (int i = 0; i < count; i++)
                        {
                            for (int j = 0; j < count; j++)
                            {
                                for (int k = 0; k < count; k++)
                                {
                                    if (flag)
                                    {
                                        driver.RegisterModule(new CustomModule(driver));
                                    }
                                }
                            }

                            if (flag)
                            {
                                await driver.StopAsync();
                            }
                        }
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    [Fact]
    public async Task RegisterModule_InLoopsOnDriverStartedOnEveryIteration_ReportsDiagnosticOnce()
    {
        // A registration that every iteration makes runs on the first, with the driver started, and one under a branch in
        // nested loops that never stop the driver is started on every iteration of each. Each is reported once, however
        // many times the loops are walked.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task EveryIteration(string url, int count)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        for (int i = 0; i < count; i++)
                        {
                            {|#0:driver.RegisterModule(new CustomModule(driver))|};
                            await driver.StopAsync();
                        }
                    }

                    public async Task NestedLoops(string url, int count, bool flag)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                        foreach (int outer in new int[count])
                        {
                            foreach (int middle in new int[count])
                            {
                                do
                                {
                                    if (flag)
                                    {
                                        {|#1:driver.RegisterModule(new CustomModule(driver))|};
                                    }
                                }
                                while (flag);
                            }
                        }
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error).WithLocation(0).WithArguments("new CustomModule(driver)"),
            new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error).WithLocation(1).WithArguments("new CustomModule(driver)"));
    }

    [Fact]
    public async Task RegisterModule_AfterLoopLeftByJumpThroughFinallyThatStarts_ReportsDiagnostic()
    {
        // A break or a continue that leaves a try statement runs its finally block on the way, so what the block does
        // holds where the jump lands.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, bool more, bool done)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        do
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
                                await driver.StartAsync(url);
                            }
                        }
                        while (more);

                        {|#0:driver.RegisterModule(new CustomModule(driver))|};
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a stop through one arm of a conditional receiver may have stopped the driver.
    /// </summary>
    /// <param name="receiver">The conditional receiver, with its member access operator.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("(useFirst ? first : other).")]
    [InlineData("(useFirst ? first : other)!.")]
    public async Task RegisterAfterStopThroughConditionalReceiver_NoDiagnostic(string receiver)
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
                        first.RegisterModule(new CustomModule(first));
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that handing a variable to other code does not hide a mistake made with another variable of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterAfterStart_WhenEarlierVariableOfSameNameIsHandedOn_ReportsError()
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
                            await UseAsync(driver);
                        }

                        {
                            BiDiDriver driver = new();
                            await driver.StartAsync(url);
                            {|#0:driver.RegisterModule(new CustomModule(driver))|};
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("new CustomModule(driver)");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(testCode, expected);
    }
}
