// <copyright file="BiDiDriver027AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver027 analyzer, which flags a RegisterEvent call whose event name is a
/// built-in protocol event.
/// </summary>
public class BiDiDriver027AnalyzerTests
{
    [Fact]
    public async Task RegisterEvent_WithBuiltInName_ReportsError()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.RegisterEvent<int>({|#0:"log.entryAdded"|}, info => Task.CompletedTask);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RegisterEvent_WithCustomName_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.RegisterEvent<int>("my.customEvent", info => Task.CompletedTask);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer>(testCode);
    }

    [Fact]
    public async Task RegisterEvent_WithNonConstantName_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, string eventName)
                    {
                        driver.RegisterEvent<int>(eventName, info => Task.CompletedTask);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer>(testCode);
    }

    [Fact]
    public async Task RegisterEvent_OnNonExecutorType_NoDiagnostic()
    {
        // A same-named RegisterEvent on a type that is not the driver is not the library's
        // method, so a built-in name is not reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class FakeExecutor
                {
                    public void RegisterEvent<T>(string eventName, Func<int, Task> eventInvoker)
                    {
                    }
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        var fake = new FakeExecutor();
                        fake.RegisterEvent<int>("log.entryAdded", i => Task.CompletedTask);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer>(testCode);
    }

    [Fact]
    public async Task NonRegisterEventInvocations_NoDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        NoOp();                     // invocation that is not a member access
                        Console.WriteLine("x");     // member access whose name is not RegisterEvent
                    }

                    private void NoOp()
                    {
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer>(testCode);
    }

    [Fact]
    public async Task UnresolvedRegisterEvent_NoDiagnostic()
    {
        // A method named RegisterEvent that does not exist yields a null symbol; the analyzer must not
        // report or crash. Cannot be reproduced against the real API.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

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
                        foo.{|CS1061:RegisterEvent<int>|}("log.entryAdded", info => Task.CompletedTask);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RegisterEvent_LibraryNotReferenced_NoDiagnostic()
    {
        // Without the WebDriverBiDi assembly, the ObservableEventName attribute type is not found, so
        // there are no built-in names and the analyzer registers no per-invocation action.
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class FakeDriver
                {
                    public void RegisterEvent<T>(string eventName, Func<int, Task> eventInvoker)
                    {
                    }
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        var driver = new FakeDriver();
                        driver.RegisterEvent<int>("log.entryAdded", i => Task.CompletedTask);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = testCode,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RegisterEvent_OnImplicitThisOrConditionalReceiver_ReportsError()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class CustomDriver : BiDiDriver
                {
                    public void Configure()
                    {
                        RegisterEvent<int>({|#0:"log.entryAdded"|}, info => Task.CompletedTask);
                    }
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver? driver, System.Func<System.Action> make)
                    {
                        make()();
                        driver?.RegisterEvent<int>({|#1:"log.entryAdded"|}, info => Task.CompletedTask);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("log.entryAdded"),
            new DiagnosticResult(BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1).WithArguments("log.entryAdded"));
    }

    /// <summary>
    /// Tests that a derived driver's own overload is not taken for the library method whose name it shares.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OwnRegisterEventOverload_NoDiagnostic()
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
                        driver.RegisterEvent<string>("log.entryAdded");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a consumer's own module host, which registers no events of its own, is not judged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterEventOnCustomModuleHost_NoDiagnostic()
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
                        CustomHost host = new();
                        await Task.Yield();
                        host.RegisterEvent<string>("log.entryAdded", info => Task.CompletedTask);
                    }
                }

                public class CustomHost : IBiDiModuleHost
                {
                    public bool IsStarted => false;

                    public Task<T> ExecuteCommandAsync<T>(CommandParameters<T> parameters, TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) where T : CommandResult => throw new NotImplementedException();

                    public Task<T> ExecuteCommandAsync<T>(CommandParameters parameters, TimeSpan? timeout = null, System.Threading.CancellationToken cancellationToken = default) where T : CommandResult => throw new NotImplementedException();

                    public void RegisterTypeInfoResolver(System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver resolver) { }

                    public void RegisterEvent<T>(string eventName, Func<EventInfo<T>, Task> eventInvoker) { }

                    public void RegisterEventPrefix<T>(string prefix, Func<EventInfo<T>, Task> eventInvoker) { }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that an override of the library's method is judged as the library's is.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterEventThroughOverride_ReportsError()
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
                        OverridingDriver driver = new();
                        await Task.Yield();
                        driver.RegisterEvent<string>({|#0:"log.entryAdded"|}, info => Task.CompletedTask);
                    }
                }

                public class OverridingDriver : BiDiDriver
                {
                    public override void RegisterEvent<T>(string eventName, Func<EventInfo<T>, Task> eventInvoker) => base.RegisterEvent(eventName, eventInvoker);
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver027_RegisterEventWithBuiltInNameAnalyzer>(testCode, expected);
    }
}
