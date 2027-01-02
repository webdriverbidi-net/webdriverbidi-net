// <copyright file="BiDiDriver043CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using Microsoft.CodeAnalysis.CodeActions;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver043 code fix provider.
/// </summary>
public class BiDiDriver043CodeFixProviderTests
{
    [Fact]
    public async Task DisposeAsync_CodeFixInsertsStopAsync()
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
                        await {|#0:driver.DisposeAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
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

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix also applies to BIDI043, the Collect-mode variant of the diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_WithCollectBehavior_CodeFixInsertsStopAsync()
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
                        await {|#0:driver.DisposeAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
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
                        await driver.StopAsync();
                        await driver.DisposeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Call StopAsync on 'driver' before calling DisposeAsync; a TransportErrorBehavior is set to Collect, and DisposeAsync discards collected errors without throwing them");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DisposeAsync_InConditional_CodeFixInsertsStopAsync()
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
                            await {|#0:driver.DisposeAsync()|};
                        }
                    }
                }
            }
            """;

        string fixedCode = """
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

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DisposeAsync_InSwitchSection_CodeFixInsertsStopAsyncInSection()
    {
        // The statements of a switch section form a statement list of their own, without a block, so
        // the stop is inserted directly before the disposal rather than wrapped in braces.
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
                                await {|#0:driver.DisposeAsync()|};
                                break;
                        }
                    }
                }
            }
            """;

        string fixedCode = """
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

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DisposeAsync_InEmbeddedConditionalStatement_CodeFixWrapsInBlock()
    {
        // The disposal is the unbraced embedded statement of an if, so it belongs to no statement
        // list and nothing can be inserted before it. Braces are added around both statements, which
        // keeps the stop inside the branch instead of hoisting it out where it would run
        // unconditionally.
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
                            await {|#0:driver.DisposeAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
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

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task MultipleDrivers_CodeFixInsertsStopAsyncForFlaggedDriver()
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
                        await {|#0:driver2.DisposeAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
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
                        await driver2.StopAsync();
                        await driver2.DisposeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver2");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AwaitUsingDeclaration_CodeFixAppendsStopAsyncToBlock()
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
                        await using BiDiDriver {|#0:driver|} = new();
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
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
                        await driver.StopAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AwaitUsingDeclaration_WhenTheFinalReturnObservesTheDriver_OffersNoFix()
    {
        // StopAsync has to go before the return, or it never runs; in front of this return it would
        // change the answer from true to false. There is no correct position, so no fix is offered and
        // the diagnostic stands for the author to resolve.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task<bool> TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using BiDiDriver {|#0:driver|} = new();
                        await driver.StartAsync("ws://localhost:9222");
                        return driver.IsStarted;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AwaitUsingDeclaration_WhenTheFinalReturnIgnoresTheDriver_InsertsStopAsyncBeforeIt()
    {
        // The return does not observe the driver, so the inserted statement both runs and leaves the
        // returned value alone.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task<int> TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using BiDiDriver {|#0:driver|} = new();
                        await driver.StartAsync("ws://localhost:9222");
                        return 42;
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task<int> TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.StopAsync();
                        return 42;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithBlockEndingInReturn_InsertsStopAsyncBeforeTheReturn()
    {
        // Appending after the return would leave the inserted statement unreachable, so it never ran.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task<int> TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await using ({|#0:driver|})
                        {
                            await driver.StartAsync("ws://localhost:9222");
                            return 42;
                        }
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task<int> TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await using (driver)
                        {
                            await driver.StartAsync("ws://localhost:9222");
                            await driver.StopAsync();
                            return 42;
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

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithSingleReturnStatementBody_InsertsStopAsyncBeforeIt()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task<int> TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await using ({|#0:driver|})
                            return 42;
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task<int> TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        BiDiDriver driver = new();
                        await using (driver)
                        {
                            await driver.StopAsync();
                            return 42;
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

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AwaitUsingStatement_WhenTheClosingThrowObservesTheDriver_OffersNoFix()
    {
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
                        await using ({|#0:driver|})
                        {
                            await driver.StartAsync("ws://localhost:9222");
                            throw new InvalidOperationException(driver.IsStarted.ToString());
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

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithBlock_CodeFixAppendsStopAsyncToBlock()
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
                        await using (BiDiDriver {|#0:driver|} = new())
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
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

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithEmbeddedStatement_CodeFixWrapsInBlock()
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
                        await using ({|#0:driver|})
                            await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        string fixedCode = """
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
                        await using (driver)
                        {
                            await driver.StartAsync("ws://localhost:9222");
                            await driver.StopAsync();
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

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the inserted StopAsync uses the receiver as written, so a field disposed through <c>this.</c> is stopped through <c>this.</c>.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_OnThisField_CodeFixInsertsStopAsyncOnThisField()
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

        string fixedCode = """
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

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered inside a synchronous member, where the inserted <c>await</c> would not compile (CS4033).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_InSynchronousMethod_NoFixOffered()
    {
        string testCode = """
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new();

                    public void Dispose()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        {|#0:this.driver.DisposeAsync()|}.AsTask().GetAwaiter().GetResult();
                    }
                }
            }
            """;

        
        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the fix inserts a global statement when the DisposeAsync is a top-level statement.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsync_InTopLevelProgram_CodeFixInsertsStopAsync()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
            BiDiDriver driver = new();
            await driver.StartAsync("ws://localhost:9222");
            await {|#0:driver.DisposeAsync()|};
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
            BiDiDriver driver = new();
            await driver.StartAsync("ws://localhost:9222");
            await driver.StopAsync();
            await driver.DisposeAsync();
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
            FixedState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that for an <c>await using var</c> declaration in a top-level program the fix appends StopAsync after the last global statement.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingDeclaration_InTopLevelProgram_CodeFixAppendsStopAsync()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
            await using BiDiDriver {|#0:driver|} = new();
            await driver.StartAsync("ws://localhost:9222");
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
            await using BiDiDriver driver = new();
            await driver.StartAsync("ws://localhost:9222");
            await driver.StopAsync();
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
            FixedState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that for an <c>await using var</c> declaration in a top-level program ending in a return the fix inserts StopAsync before the return, where it is reachable.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingDeclaration_InTopLevelProgramEndingWithReturn_CodeFixInsertsBeforeReturn()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
            await using BiDiDriver {|#0:driver|} = new();
            await driver.StartAsync("ws://localhost:9222");
            return 0;
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
            await using BiDiDriver driver = new();
            await driver.StartAsync("ws://localhost:9222");
            await driver.StopAsync();
            return 0;
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
            FixedState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that for <c>await using (this.driver) { ... }</c> the fix appends StopAsync on <c>this.driver</c> to the body.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingStatement_WithThisFieldExpression_CodeFixAppendsStopAsyncOnThisField()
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

        string fixedCode = """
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
                        await using (this.driver)
                        {
                            await this.driver.StartAsync("ws://localhost:9222");
                            await this.driver.StopAsync();
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an <c>await using var</c> declaration inside the block of an unrelated using statement is not mistaken for that statement's declaration: StopAsync is appended to the declaration's own block.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingDeclaration_NestedInsideAnotherUsingBlock_CodeFixAppendsToInnerBlock()
    {
        string testCode = """
            using System.IO;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        using (MemoryStream stream = new())
                        {
                            await using BiDiDriver {|#0:driver|} = new();
                            await driver.StartAsync("ws://localhost:9222");
                        }
                    }
                }
            }
            """;

        string fixedCode = """
            using System.IO;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        using (MemoryStream stream = new())
                        {
                            await using BiDiDriver driver = new();
                            await driver.StartAsync("ws://localhost:9222");
                            await driver.StopAsync();
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that for an <c>await using var</c> declaration in a block ending with a throw the fix
    /// inserts StopAsync before the throw, where it is reachable.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingDeclaration_InBlockEndingWithThrow_CodeFixInsertsBeforeThrow()
    {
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
                        await using BiDiDriver {|#0:driver|} = new();
                        await driver.StartAsync("ws://localhost:9222");
                        throw new InvalidOperationException();
                    }
                }
            }
            """;

        string fixedCode = """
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
                        await using BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.StopAsync();
                        throw new InvalidOperationException();
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver");

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AwaitUsingStatement_WithEmptyBlock_AppendsStopAsync()
    {
        // An empty body has no closing statement to insert in front of, so the stop is appended.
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
                        await using ({|#0:driver|})
                        {
                        }
                    }
                }
            }
            """;

        string fixedCode = """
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
                        await using (driver)
                        {
                            await driver.StopAsync();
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

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered when the scope's last statement leaves no reachable end point.
    /// Appending StopAsync after an if/else that returns from both arms would be unreachable code that
    /// never runs, while the analyzer's textual check would see it and stop reporting.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingDeclaration_WhenEveryPathAlreadyReturned_OffersNoFix()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task<bool> TestMethod(bool flag)
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using BiDiDriver {|#0:driver|} = new();
                        await driver.StartAsync("ws://localhost:9222");
                        if (flag)
                        {
                            return true;
                        }
                        else
                        {
                            return false;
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

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an await using statement with an empty block is handled: the scope has no last
    /// statement, so its end point is reachable and the fix appends StopAsync to the empty block.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AwaitUsingStatement_WithEmptyBlock_CodeFixAppendsStopAsync()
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
                        driver.TransportConfiguration.ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await driver.StartAsync("ws://localhost:9222");
                        await using ({|#0:driver|})
                        {
                        }
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        driver.TransportConfiguration.ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await driver.StartAsync("ws://localhost:9222");
                        await using (driver)
                        {
                            await driver.StopAsync();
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

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FixAll_TwoAwaitUsingDriversInOneScope_StopsBoth()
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
                        await using BiDiDriver {|#0:first|} = new();
                        await using BiDiDriver {|#1:second|} = new();
                        await first.StartAsync("ws://localhost:9222");
                        await second.StartAsync("ws://localhost:9223");
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using BiDiDriver first = new();
                        await using BiDiDriver second = new();
                        await first.StartAsync("ws://localhost:9222");
                        await second.StartAsync("ws://localhost:9223");
                        await first.StopAsync();
                        await second.StopAsync();
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            BatchFixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("first"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(1).WithArguments("second"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    /// <summary>
    /// Tests that no fix is offered for a DisposeAsync that is the expression body of a member, a lambda
    /// or a local function, which has no statement to insert StopAsync before.
    /// </summary>
    /// <param name="member">The member holding the expression-bodied DisposeAsync.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("public async ValueTask DisposeAsync() => await Dispose(new WebDriverBiDi.Protocol.Transport() { ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect }, this.driver.DisposeAsync()); private static ValueTask Dispose(object transport, ValueTask disposal) => disposal;")]
    [InlineData("public async Task TestMethod() { new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect; Func<Task> cleanup = async () => await this.driver.DisposeAsync(); await cleanup(); }")]
    [InlineData("public Task TestMethod() { new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect; Func<Task> cleanup = async () => await this.driver.DisposeAsync(); return cleanup(); }")]
    [InlineData("public async Task TestMethod() { new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect; async Task Cleanup() => await this.driver.DisposeAsync(); await Cleanup(); }")]
    public async Task ExpressionBodiedDisposeAsync_OffersNoCodeFix(string member)
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

                    MEMBER
                }
            }
            """.Replace("MEMBER", member, StringComparison.Ordinal);

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered when the return that ends an <c>await using</c> scope calls or awaits
    /// something, which may reach the driver through a wrapper or a task started earlier; StopAsync in
    /// front of it would change what it returns.
    /// </summary>
    /// <param name="returnStatement">The statement that ends the scope.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("return await wrapper.GetTitleAsync();")]
    [InlineData("return wrapper.GetTitleAsync().GetAwaiter().GetResult();")]
    [InlineData("return await pending;")]
    public async Task AwaitUsingScopeEndingInReturnThatCallsOrAwaits_OffersNoCodeFix(string returnStatement)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class Wrapper
                {
                    public Wrapper(BiDiDriver driver)
                    {
                    }

                    public Task<string> GetTitleAsync() => Task.FromResult(string.Empty);
                }

                public class TestClass
                {
                    public async Task<string> TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        Wrapper wrapper = new Wrapper(driver);
                        Task<string> pending = wrapper.GetTitleAsync();
                        {{returnStatement}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered when the return that ends an <c>await using</c> scope reads the driver, however
    /// the scope and the return spell it.
    /// </summary>
    /// <param name="resource">The resource of the <c>await using</c> statement.</param>
    /// <param name="returned">The expression that reads the driver.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("(this.driver)", "this.driver.IsStarted")]
    [InlineData("this.driver!", "(this.driver).IsStarted")]
    [InlineData("this.driver", "driver.IsStarted")]
    public async Task AwaitUsingScopeEndingInReturnThatReadsDriver_OffersNoCodeFix(string resource, string returned)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

                    public async Task<bool> TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await using ({{resource}})
                        {
                            return {{returned}};
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered inside a <c>lock</c> statement, which cannot hold the <c>await</c> of the stop.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DisposeAsyncInsideLock_OffersNoCodeFix()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                        await Task.Yield();
                        lock (this)
                        {
                            _ = this.driver.DisposeAsync();
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a comment above an unbraced disposal is kept when braces are added around it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CommentAboveUnbracedDisposal_IsKeptInsideTheBlock()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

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
                            // Clean up.
                            await {|#0:driver.DisposeAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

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
                            // Clean up.
                            await driver.StopAsync();
                            await driver.DisposeAsync();
                        }
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered when a conditional directive precedes the place where the stop would go.
    /// </summary>
    /// <param name="body">The body of the method.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("""
        BiDiDriver driver = new();
        #if true
        await driver.StartAsync("ws://localhost:9222");
        #endif
        await driver.DisposeAsync();
        """)]
    [InlineData("""
        BiDiDriver driver = new();
        #if false
        await Task.Yield();
        #else
        await driver.DisposeAsync();
        #endif
        """)]
    [InlineData("""
        await using BiDiDriver driver = new();
        #if true
        await driver.StartAsync("ws://localhost:9222");
        #endif
        """)]
    [InlineData("""
        await using BiDiDriver driver = new();
        await driver.StartAsync("ws://localhost:9222");
        #if true
        return;
        #endif
        """)]
    public async Task ConditionalDirectiveBeforeInsertionPoint_OffersNoCodeFix(string body)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
            {{body}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a driver whose name is a keyword keeps its escape in the inserted call.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await using (BiDiDriver @event = new BiDiDriver()) { await @event.StartAsync(\"ws://localhost:9222\"); }")]
    [InlineData("await using BiDiDriver @event = new BiDiDriver(); await @event.StartAsync(\"ws://localhost:9222\");")]
    public async Task EscapedDriverName_IsKeptEscaped(string statement)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod()
                {
                    new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                    {{statement}}
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("await @event.StopAsync();", fixedText);
    }

    /// <summary>
    /// Tests that no fix is offered when the statement that disposes the driver declares it, which nothing before it
    /// can name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DriverDeclaredInTheStatementOfTheDisposal_OffersNoCodeFix()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(string url)
                {
                    new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                    int count = 0;
                    for (BiDiDriver driver = new BiDiDriver(); count < 1; await driver.DisposeAsync())
                    {
                        await driver.StartAsync(url);
                        count++;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered, and nothing fails, for a declaration that has no name yet.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UnfinishedDeclaration_OffersNoCodeFix()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod()
                {
                    new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                    await using BiDiDriver 
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that the fix stops a driver disposed through ConfigureAwait or a null-conditional access, the latter only
    /// when it is not null.
    /// </summary>
    /// <param name="statements">The statements that dispose the driver.</param>
    /// <param name="expected">The statements the fix produces.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await using (driver.ConfigureAwait(false)) { await driver.StartAsync(url); }", "await using (driver.ConfigureAwait(false)) { await driver.StartAsync(url); await driver.StopAsync(); }")]
    [InlineData("await using (var resource = driver.ConfigureAwait(false)) { }", "await using (var resource = driver.ConfigureAwait(false)) { await driver.StopAsync(); }")]
    [InlineData("await using var resource = driver.ConfigureAwait(false); await driver.StartAsync(url);", "await using var resource = driver.ConfigureAwait(false); await driver.StartAsync(url); await driver.StopAsync();")]
    [InlineData("await (driver?.DisposeAsync() ?? default);", "if (driver != null) { await driver.StopAsync(); } await (driver?.DisposeAsync() ?? default);")]
    [InlineData("if (url is null) await (driver?.DisposeAsync() ?? default);", "if (url is null) { if (driver != null) { await driver.StopAsync(); } await (driver?.DisposeAsync() ?? default); }")]
    public async Task ConfiguredOrConditionalDisposal_CodeFixInsertsStopAsync(string statements, string expected)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver, string url)
                {
                    new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                    {{statements}}
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains(expected, string.Join(" ", fixedText.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>
    /// Tests that a program written on one line, which has no line break to copy, is fixed.
    /// </summary>
    /// <param name="disposal">The statements that dispose the driver.</param>
    /// <param name="expected">The end of the program after the fix.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver driver = new(); await driver.DisposeAsync();", "await driver.StopAsync(); await driver.DisposeAsync();")]
    [InlineData("await using BiDiDriver driver = new();", "await using BiDiDriver driver = new(); await driver.StopAsync();")]
    public async Task ProgramOnOneLine_IsFixed(string disposal, string expected)
    {
        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>($"using WebDriverBiDi; new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect; {disposal}", referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.EndsWith(expected, string.Join(" ", fixedText.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>
    /// Tests that the fix is offered ahead of a returned expression only where the expression cannot use the driver.
    /// </summary>
    /// <param name="expression">The returned expression.</param>
    /// <param name="isOffered">Whether the fix is offered.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("page.Title", false)]
    [InlineData("page[0]", false)]
    [InlineData("new Snapshot(page)", false)]
    [InlineData("page.Name", true)]
    [InlineData("page.Count", true)]
    [InlineData("text[0]", true)]
    [InlineData("new Exception(text)", true)]
    [InlineData("new Plain()", true)]
    public async Task ReturnedExpressionThatMayUseTheDriver_OffersNoCodeFix(string expression, bool isOffered)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class Page
            {
                private readonly BiDiDriver driver;

                public int Count;

                public Page(BiDiDriver driver) => this.driver = driver;

                public string Name { get; } = "page";

                public string Title => this.driver.Session.ToString();

                public string this[int index] => this.driver.Session.ToString();
            }

            public class Snapshot
            {
                public Snapshot(Page page) => this.Title = page.Title;

                public string Title { get; }
            }

            public class Plain
            {
            }

            public class TestClass
            {
                public async Task<object> TestMethod(string text)
                {
                    new WebDriverBiDi.Protocol.Transport().ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect;
                    await using BiDiDriver driver = new BiDiDriver();
                    await driver.StartAsync(text);
                    Page page = new Page(driver);
                    return {{expression}};
                }
            }
            """;

        AnalyzerTestHelpers.CodeActionsResult result = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        Assert.Equal(isOffered ? 1 : 0, result.Actions.Count);
    }
}
