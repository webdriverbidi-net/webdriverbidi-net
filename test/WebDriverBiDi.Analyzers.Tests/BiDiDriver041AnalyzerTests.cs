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
}
