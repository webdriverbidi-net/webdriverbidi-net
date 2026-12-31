// <copyright file="BiDiDriver041AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver041 analyzer.
/// </summary>
public class BiDiDriver041AnalyzerTests
{
    [Fact]
    public async Task DriverNeverDisposed_ReportsWarning()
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
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver {|#0:driver|} = new BiDiDriver();
                        await driver.StartAsync(url);
                        await driver.StopAsync();
                    }
                }
            }
            """;

        await VerifyAsync(testCode, Expect("BiDiDriver", "driver"));
    }

    [Fact]
    public async Task TransportAndConnectionNeverDisposed_ReportWarnings()
    {
        // A derived connection type is named by the library type it derives from.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(Connection existing)
                    {
                        Transport {|#0:transport|} = new Transport(existing);
                        WebSocketConnection {|#1:connection|} = new WebSocketConnection();
                    }
                }
            }
            """;

        await VerifyAsync(testCode, Expect("Transport", "transport"), Expect("Connection", "connection", 1));
    }

    [Fact]
    public async Task DerivedDriverNeverDisposed_ReportsWarning()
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
                    public class CustomDriver : BiDiDriver
                    {
                    }

                    public void TestMethod()
                    {
                        CustomDriver {|#0:driver|} = new CustomDriver();
                    }
                }
            }
            """;

        await VerifyAsync(testCode, Expect("BiDiDriver", "driver"));
    }

    [Fact]
    public async Task DriverPassedOnlyToModuleConstructor_ReportsWarning()
    {
        // A module holds the driver to issue commands through it; it does not dispose it.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public class CustomModule : Module
                    {
                        public CustomModule(IBiDiModuleHost driver)
                            : base(driver)
                        {
                        }

                        public override string ModuleName => "custom";
                    }

                    public void TestMethod()
                    {
                        BiDiDriver {|#0:driver|} = new BiDiDriver();
                        driver.RegisterModule(new CustomModule(driver));
                    }
                }
            }
            """;

        await VerifyAsync(testCode, Expect("BiDiDriver", "driver"));
    }

    [Fact]
    public async Task TwoDriversInOneDeclarationNeverDisposed_ReportWarnings()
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
                    public void TestMethod()
                    {
                        BiDiDriver {|#0:first|} = new BiDiDriver(), {|#1:second|} = new BiDiDriver();
                    }
                }
            }
            """;

        await VerifyAsync(testCode, Expect("BiDiDriver", "first"), Expect("BiDiDriver", "second", 1));
    }

    [Fact]
    public async Task AwaitUsingDeclaration_NoDiagnostic()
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
                    public async Task TestMethod(string url)
                    {
                        await using BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url);
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task DisposeAsyncCalled_NoDiagnostic()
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
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        try
                        {
                            await driver.StartAsync(url);
                        }
                        finally
                        {
                            await driver.DisposeAsync();
                        }

                        WebSocketConnection connection = new WebSocketConnection();
                        await (connection?.DisposeAsync() ?? default);
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task AwaitUsingStatement_NoDiagnostic()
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
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await using (driver)
                        {
                        }
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task OwnershipHandedOn_NoDiagnostic()
    {
        // A connection handed to a transport, a transport handed to a driver, and an instance passed or stored are
        // each disposed by whatever received them.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    private Transport? storedTransport;

                    private static void Use(BiDiDriver driver)
                    {
                    }

                    public async Task TestMethod()
                    {
                        WebSocketConnection connection = new WebSocketConnection();
                        Transport transport = new Transport(connection);
                        await using BiDiDriver owner = new BiDiDriver(TimeSpan.FromSeconds(10), transport);

                        BiDiDriver passed = new BiDiDriver();
                        Use(passed);

                        Transport stored = new Transport(connection);
                        this.storedTransport = stored;
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task DriverReturned_NoDiagnostic()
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
                    public BiDiDriver TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        return driver;
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task InstancesNotCreatedHere_NoDiagnostic()
    {
        // An instance from a factory or a parameter may be owned elsewhere, and neither a declaration without an
        // initializer nor an unrelated creation is a resource this rule tracks.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    private static BiDiDriver CreateDriver() => new BiDiDriver();

                    public void TestMethod(Connection connection)
                    {
                        BiDiDriver driver = CreateDriver();
                        Connection alias;
                        object other = new object();
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    private static DiagnosticResult Expect(string typeName, string variableName, int location = 0)
    {
        return new DiagnosticResult(BiDiDriver041_UndisposedDriverResourceAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(location)
            .WithArguments(typeName, variableName);
    }

    private static async Task VerifyAsync(string testCode, params DiagnosticResult[] expected)
    {
        RealAssemblyAnalyzerTest<BiDiDriver041_UndisposedDriverResourceAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.AddRange(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DriverDisposedThroughConfigureAwaitOrHandedToConsumerCode_ReportsNothing()
    {
        // The ConfigureAwait forms CA2007 asks for, a derived driver's own method, a consumer's extension method, and a
        // lambda that returns the driver each dispose it or hand it on. A framework member such as ToString does not.
        string testCode = """
            using System;
            using System.Runtime.CompilerServices;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public static class GlobalDriverExtensions
            {
                public static Task GlobalShutdownAsync(this BiDiDriver driver) => driver.DisposeAsync().AsTask();
            }

            namespace TestApp
            {
                public class ClosingDriver : BiDiDriver
                {
                    public Task CloseAsync() => this.DisposeAsync().AsTask();
                }

                public static class DriverExtensions
                {
                    public static Task ShutdownAsync(this BiDiDriver driver) => driver.DisposeAsync().AsTask();
                }

                public class TestClass
                {
                    public async Task<Lazy<BiDiDriver>> TestMethod()
                    {
                        BiDiDriver statement = new BiDiDriver();
                        await using (statement.ConfigureAwait(false))
                        {
                        }

                        BiDiDriver declared = new BiDiDriver();
                        await using ConfiguredAsyncDisposable resource = declared.ConfigureAwait(false);

                        BiDiDriver classic = new BiDiDriver();
                        await using (ConfiguredAsyncDisposable classicResource = classic.ConfigureAwait(false))
                        {
                        }

                        ClosingDriver closing = new ClosingDriver();
                        await closing.CloseAsync();

                        BiDiDriver extended = new BiDiDriver();
                        await extended.ShutdownAsync();

                        BiDiDriver global = new BiDiDriver();
                        await global.GlobalShutdownAsync();

                        BiDiDriver {|#0:printed|} = new BiDiDriver();
                        printed.ToString();

                        BiDiDriver {|#1:configured|} = new BiDiDriver();
                        _ = configured.ConfigureAwait(false);

                        BiDiDriver lazy = new BiDiDriver();
                        return new Lazy<BiDiDriver>(() => lazy);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver041_UndisposedDriverResourceAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("BiDiDriver", "printed"),
            new DiagnosticResult(BiDiDriver041_UndisposedDriverResourceAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(1).WithArguments("BiDiDriver", "configured"));
    }

    /// <summary>
    /// Tests that a local given its instance by an assignment after its declaration is reported at the assignment.
    /// </summary>
    /// <param name="statements">The statements, with the reported local marked.</param>
    /// <param name="typeName">The name of the resource type.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver driver; {|#0:driver|} = new BiDiDriver(TimeSpan.FromSeconds(5)); await driver.StartAsync(\"ws://localhost\");", "BiDiDriver")]
    [InlineData("Transport? driver = null; if (flag) { {|#0:driver|} = new(); }", "Transport")]
    public async Task LocalAssignedAfterDeclaration_NeverDisposed_ReportsWarning(string statements, string typeName)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(
            CreateLaterAssignmentTestCode(statements),
            new DiagnosticResult(BiDiDriver041_UndisposedDriverResourceAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments(typeName, "driver"));
    }

    /// <summary>
    /// Tests that an assignment is not reported when the local is disposed or handed on, when its target is not a
    /// local declared by a declarator, or when it creates something else.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver? driver = null; try { driver = new BiDiDriver(TimeSpan.FromSeconds(5)); } finally { if (driver is not null) { await driver.DisposeAsync(); } }")]
    [InlineData("BiDiDriver driver; driver = new BiDiDriver(TimeSpan.FromSeconds(5)); this.field = driver;")]
    [InlineData("field = new BiDiDriver(TimeSpan.FromSeconds(5));")]
    [InlineData("parameter = new BiDiDriver(TimeSpan.FromSeconds(5));")]
    [InlineData("Create(out BiDiDriver created); created = new BiDiDriver(TimeSpan.FromSeconds(5));")]
    [InlineData("object other; other = new object();")]
    [InlineData("BiDiDriver driver; driver = Make(); this.field.Session.ToString();")]
    public async Task LocalAssignedAfterDeclaration_OwnedElsewhereOrNotAResource_NoDiagnostic(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(CreateLaterAssignmentTestCode(statements));
    }

    [Fact]
    public async Task DriverPlacedInAnonymousObjectOrReturnedByLocalFunction_NoDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public object TestMethod()
                    {
                        BiDiDriver local = new BiDiDriver();
                        BiDiDriver GetLocal() => local;

                        BiDiDriver named = new BiDiDriver();
                        BiDiDriver anonymous = new BiDiDriver();
                        return new { anonymous, Named = named, Getter = (Func<BiDiDriver>)GetLocal };
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(testCode);
    }

    [Fact]
    public async Task DriverDeclaredUnderLabel_IsJudgedInTheEnclosingBlock()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task Disposed(bool again)
                    {
                        top: BiDiDriver driver = new BiDiDriver();
                        await driver.DisposeAsync();
                        if (again)
                        {
                            goto top;
                        }
                    }

                    public void Leaked(bool again)
                    {
                        top: BiDiDriver {|#0:driver|} = new BiDiDriver();
                        if (again)
                        {
                            goto top;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver041_UndisposedDriverResourceAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("BiDiDriver", "driver"));
    }

    private static string CreateLaterAssignmentTestCode(string statements)
    {
        return $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver field = new BiDiDriver(TimeSpan.FromSeconds(5));

                    public async Task TestMethod(BiDiDriver parameter, bool flag)
                    {
                        {{statements}}
                        await Task.Yield();
                    }

                    private static BiDiDriver Make() => new BiDiDriver(TimeSpan.FromSeconds(5));

                    private static void Create(out BiDiDriver created) => created = Make();
                }
            }
            """;
    }


    [Fact]
    public async Task DriverGivenAnotherNameOrType_IsHandedOn()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public IAsyncDisposable AsConversion()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        IAsyncDisposable? disposable = driver as IAsyncDisposable;
                        return disposable!;
                    }

                    public IAsyncDisposable Coalesced(IAsyncDisposable? other)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        return other ?? driver;
                    }

                    public async Task Pattern()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        if (driver is IAsyncDisposable disposable)
                        {
                            await disposable.DisposeAsync();
                        }
                    }

                    public async Task ReceiverThroughAs()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await (driver as IAsyncDisposable).DisposeAsync();
                    }

                    public bool OnlyTested()
                    {
                        BiDiDriver {|#0:driver|} = new BiDiDriver();
                        return driver is IAsyncDisposable;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver041_UndisposedDriverResourceAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("BiDiDriver", "driver"));
    }

    /// <summary>
    /// Tests that a driver disposed by a <c>using</c> or handed on, under any wrapper an expression can be written
    /// under, is not reported.
    /// </summary>
    /// <param name="returnType">The method's return type.</param>
    /// <param name="statements">The statements.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("async Task", "BiDiDriver driver; await using (driver = new BiDiDriver()) { }")]
    [InlineData("async Task", "BiDiDriver driver; await using ((driver = new BiDiDriver())) { }")]
    [InlineData("async Task", "BiDiDriver driver; await using ((driver = new BiDiDriver()).ConfigureAwait(false)) { }")]
    [InlineData("async Task", "BiDiDriver driver; await using var scope = (driver = new BiDiDriver()).ConfigureAwait(false);")]
    [InlineData("async Task", "BiDiDriver driver = new(); await using ((driver)) { }")]
    [InlineData("async Task", "BiDiDriver driver = new(); await using (driver!) { }")]
    [InlineData("async Task", "BiDiDriver driver = new(); await using ((IAsyncDisposable)driver) { }")]
    [InlineData("object?", "BiDiDriver driver = new(); return flag switch { true => driver, _ => null };")]
    [InlineData("object", "BiDiDriver driver = new(); return (driver, 1);")]
    [InlineData("void", "BiDiDriver driver = new(); Register((Func<ValueTask>)driver.DisposeAsync);")]
    [InlineData("void", "BiDiDriver driver = new(); cleanup = driver.DisposeAsync;")]
    [InlineData("Func<ValueTask>", "BiDiDriver driver = new(); return driver.DisposeAsync;")]
    public async Task Driver_DisposedOrHandedOnThroughWrapper_NoDiagnostic(string returnType, string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(CreateWrapperSource(returnType, statements));
    }

    /// <summary>
    /// Tests that a driver created under a wrapper and never disposed is reported, also when its assignment is written
    /// inside another expression that does not dispose it.
    /// </summary>
    /// <param name="statements">The statements, with the driver marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver {|#0:driver|} = (new BiDiDriver());")]
    [InlineData("BiDiDriver driver; {|#0:driver|} = (new BiDiDriver())!;")]
    [InlineData("BiDiDriver driver; ({|#0:driver|} = new BiDiDriver()).ToString();")]
    [InlineData("BiDiDriver driver; var configured = ({|#0:driver|} = new BiDiDriver()).ConfigureAwait(false);")]
    public async Task Driver_CreatedUnderWrapperAndNotDisposed_ReportsWarning(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(
            CreateWrapperSource("void", statements),
            new DiagnosticResult(BiDiDriver041_UndisposedDriverResourceAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("BiDiDriver", "driver"));
    }

    /// <summary>
    /// Tests that a driver disposed through a delegate kept in a local, by an extension property, or by a property of its
    /// own type is not reported, and that reading a property that exposes a module, say, does not count.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="isReported">Whether the driver is reported.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver {|#0:driver|} = new(); Func<ValueTask> dispose = driver.DisposeAsync; await dispose();", false)]
    [InlineData("BiDiDriver {|#0:driver|} = new(); await driver.Closed;", false)]
    [InlineData("ClosingDriver {|#0:driver|} = new(); await driver.Shut;", false)]
    [InlineData("ClosingDriver {|#0:driver|} = new(); await driver.Ended;", false)]
    [InlineData("ClosingDriver {|#0:driver|} = new(); if (driver?.Shut is { } shut) { await shut; }", false)]
    [InlineData("ClosingDriver {|#0:driver|} = new(); _ = driver.Label;", true)]
    [InlineData("BiDiDriver {|#0:driver|} = new(); _ = driver.IsStarted;", true)]
    public async Task Driver_UsedThroughADelegateOrAProperty_ReportedUnlessThatMayDisposeIt(string statements, bool isReported)
    {
        string source = CreateWrapperSource("async Task", statements) + """

            namespace TestApp
            {
                public class ClosingDriver : BiDiDriver
                {
                    public Task Shut => this.DisposeAsync().AsTask();

                    public ValueTask Ended => this.DisposeAsync();

                    public string Label => string.Empty;
                }

                public static class DriverExtensions
                {
                    extension(BiDiDriver driver)
                    {
                        public Task Closed => driver.DisposeAsync().AsTask();
                    }
                }
            }
            """;
        DiagnosticResult[] expected = isReported
            ? [new DiagnosticResult(BiDiDriver041_UndisposedDriverResourceAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("BiDiDriver", "driver")]
            : [];
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(source, expected);
    }

    private static string CreateWrapperSource(string returnType, string statements)
    {
        return $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    private Func<ValueTask>? cleanup;

                    public {{returnType}} TestMethod(bool flag)
                    {
                        {{statements}}
                    }

                    private static void Register(Func<ValueTask> callback)
                    {
                    }
                }
            }
            """;
    }

    /// <summary>
    /// Tests that a driver that reaches another owner is not reported, however it is handed on.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver? driver = new(); await using (driver as IAsyncDisposable) { }")]
    [InlineData("BiDiDriver? driver = new(); await using (flag ? driver : other) { }")]
    [InlineData("BiDiDriver? driver = new(); switch (driver) { case IAsyncDisposable disposable: await disposable.DisposeAsync(); break; }")]
    [InlineData("BiDiDriver? driver = new(); Reference(ref driver);")]
    [InlineData("BiDiDriver? driver; this.kept = driver = new BiDiDriver();")]
    [InlineData("BiDiDriver? driver; return driver = new BiDiDriver();")]
    [InlineData("BiDiDriver? driver; Use(driver = new BiDiDriver());")]
    public async Task DriverHandedOnInAnotherForm_NoDiagnostic(string statement)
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
                    private BiDiDriver? kept;

                    private static void Reference(ref BiDiDriver? value) { ref BiDiDriver? alias = ref value; alias = null; }

                    private static void Use(object? value) { }

                    public async Task<object?> TestMethod(BiDiDriver? other, bool flag)
                    {
                        {{statement}}
                        return null;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that inspecting a driver, or constructing a module with it, does not hand the driver on.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver? {|#0:driver|} = new(); await Task.Yield(); switch (driver) { case null: break; default: break; }")]
    [InlineData("BiDiDriver? driver; {|#0:driver|} = new BiDiDriver(); await Task.Yield();")]
    [InlineData("BiDiDriver? driver; ({|#0:driver|}) = new BiDiDriver(); await Task.Yield();")]
    [InlineData("BiDiDriver? driver; _ = new CustomModule({|#0:driver|} = new BiDiDriver()); await Task.Yield();")]
    public async Task DriverMerelyInspectedOrGivenToModule_ReportsDiagnostic(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }

                public class TestClass
                {
                    private BiDiDriver? kept;

                    private static void Reference(ref BiDiDriver? value) { ref BiDiDriver? alias = ref value; alias = null; }

                    private static void Use(object? value) { }

                    public async Task<object?> TestMethod(BiDiDriver? other, bool flag)
                    {
                        {{statement}}
                        return null;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver041_UndisposedDriverResourceAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("BiDiDriver", "driver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(testCode, expected);
    }
}
