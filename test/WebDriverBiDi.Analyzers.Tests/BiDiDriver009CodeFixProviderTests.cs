// <copyright file="BiDiDriver009CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver009 code fix provider.
/// </summary>
public class BiDiDriver009CodeFixProviderTests
{
    [Fact]
    public async Task ExecuteCommandAsync_NoStartAsyncInMethod_NoFixOffered()
    {
        // The fix relocates the command after an existing StartAsync call. When no StartAsync
        // exists anywhere in the method, the diagnostic still fires but no fix can be built,
        // so none may be offered (previously the provider threw while building the fix).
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
                        await {|#0:driver.ExecuteCommandAsync(new StatusCommandParameters())|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("ExecuteCommandAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExecuteCommandAsync_InTopLevelProgram_NoFixOffered()
    {
        // The fix rearranges statements of a method declaration, which does not exist in a
        // top-level program; the diagnostic still fires there, but no fix may be offered.
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            BiDiDriver driver = new();
            await {|#0:driver.ExecuteCommandAsync(new StatusCommandParameters())|};
            await driver.StartAsync("ws://localhost:9222");
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("ExecuteCommandAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
            FixedState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExecuteCommandAsync_StartAsyncOnFieldReceiverIgnored_CodeFixMovesAfterMatchingStartAsync()
    {
        // A StartAsync whose receiver chain does not end in a simple identifier (a driver held
        // in a field accessed through `this`) yields no variable name and must not be treated
        // as the start of the local driver; the fix moves the command after the matching
        // StartAsync on the local variable.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private BiDiDriver other = new BiDiDriver(TimeSpan.FromSeconds(30));

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.ExecuteCommandAsync(new StatusCommandParameters())|};
                        await this.other.StartAsync("ws://otherhost:9222");
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private BiDiDriver other = new BiDiDriver(TimeSpan.FromSeconds(30));

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await this.other.StartAsync("ws://otherhost:9222");
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.ExecuteCommandAsync(new StatusCommandParameters());
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("ExecuteCommandAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FixAll_WithTwoCommandsBeforeStartAsync_MovesBothAndKeepsTheirOrder()
    {
        // Fixed one at a time, the first fix moves the later command with it; fixed all at once, the later
        // command is moved first and the earlier one lands ahead of it. Either way they keep their order.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.BrowsingContext.GetTreeAsync(new GetTreeCommandParameters())|};
                        await {|#1:driver.Session.StatusAsync(new StatusCommandParameters())|};
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.BrowsingContext.GetTreeAsync(new GetTreeCommandParameters());
                        await driver.Session.StatusAsync(new StatusCommandParameters());
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(1)
            .WithArguments("StatusAsync"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_WithAStatementBetweenTwoCommands_MovesTheCommandsAndLeavesTheStatement()
    {
        // Only the commands the analyzer reports move with the one being fixed; the statement between them stays
        // ahead of StartAsync, where it was written.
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
                        await {|#0:driver.Session.StatusAsync(new StatusCommandParameters())|};
                        System.Console.WriteLine("between");
                        await {|#1:driver.Session.EndAsync()|};
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        string fixedCode = """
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
                        System.Console.WriteLine("between");
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.Session.StatusAsync(new StatusCommandParameters());
                        await driver.Session.EndAsync();
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(1)
            .WithArguments("EndAsync"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FixAll_WithACommandNoFixCanMove_MovesTheOtherAndLeavesIt()
    {
        // The second driver is never started, so no fix is offered for its command. Fix all must pass over that
        // diagnostic to fix the one after it, and then stop once only the unfixable diagnostic remains.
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
                        BiDiDriver other = new();
                        await {|#0:driver.Session.StatusAsync(new StatusCommandParameters())|};
                        await {|#1:other.Session.StatusAsync(new StatusCommandParameters())|};
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        string fixedCode = """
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
                        BiDiDriver other = new();
                        await {|#0:other.Session.StatusAsync(new StatusCommandParameters())|};
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.Session.StatusAsync(new StatusCommandParameters());
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(1)
            .WithArguments("StatusAsync"));
        testState.FixedState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExecuteCommandAsync_CodeFixMovesAfterStartAsync()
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
                        await {|#0:driver.ExecuteCommandAsync(new StatusCommandParameters())|};
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        string fixedCode = """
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

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("ExecuteCommandAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ModuleCommand_CodeFixMovesAfterStartAsync()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CommandBeforeStart_WithStatementAfterStart_CodeFixInsertsCorrectly()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Script;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.Script.GetRealmsAsync();
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Script;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.BrowsingContext.GetTreeAsync();
                        await driver.Script.GetRealmsAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CommandBeforeStart_WithStartAsyncInTryBlock_InsertsInsideTryAfterStartAsync()
    {
        // When StartAsync is nested inside a try block, the moved command must be placed immediately
        // after StartAsync within that same block, not after the whole try/finally statement.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        finally
                        {
                            await driver.StopAsync();
                        }
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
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
                            await driver.StartAsync("ws://localhost:9222");
                            await driver.BrowsingContext.GetTreeAsync();
                        }
                        finally
                        {
                            await driver.StopAsync();
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExecuteCommandAsync_WithStartAsyncAsEmbeddedStatement_NoFixOffered()
    {
        // An unbraced embedded StartAsync has a statement, not a block, for its parent, so there is no statement list to insert the command into. The fix must decline rather than fail while it is being built.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool startNow)
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                        if (startNow)
                            await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExecuteCommandAsync_WithStartAsyncInsideIfBlock_NoFixOffered()
    {
        // Moving the command into the branch would make it conditional, which is a different program from the one the diagnostic asked to correct.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(bool startNow)
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                        if (startNow)
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CommandDeclaringLocalUsedBeforeStart_NoFixOffered()
    {
        // The command declares a local that a statement between it and the start uses. Moving the declaration below that use would not compile.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        GetTreeCommandResult tree = await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                        System.Console.WriteLine(tree.ContextTree.Count);
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CommandDeclaringLocalUsedAfterTry_NoFixOffered()
    {
        // The command declares a local used after the try statement. Moving the declaration into the try block would put that use out of scope.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        GetTreeCommandResult tree = await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        finally
                        {
                            await driver.StopAsync();
                        }

                        System.Console.WriteLine(tree.ContextTree.Count);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CommandDeclaringLocalUsedAfterStart_CodeFixMovesAfterStartAsync()
    {
        // A local declared by the command and used only after the start moves with the command, and every use still follows the declaration in the same block.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        GetTreeCommandResult tree = await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                        await driver.StartAsync("ws://localhost:9222");
                        System.Console.WriteLine(tree.ContextTree.Count);
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.StartAsync("ws://localhost:9222");
                        GetTreeCommandResult tree = await driver.BrowsingContext.GetTreeAsync();
                        System.Console.WriteLine(tree.ContextTree.Count);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CommandBeforeStart_WithStartAsyncInUsingBlock_InsertsInsideUsingAfterStartAsync()
    {
        // A using block is entered unconditionally and exactly once, so the command may move into it just as it may move into a try block.
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                        using (System.IO.StringReader reader = new(""))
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
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        using (System.IO.StringReader reader = new(""))
                        {
                            await driver.StartAsync("ws://localhost:9222");
                            await driver.BrowsingContext.GetTreeAsync();
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the moved command takes its own comments with it (the one above it and the one on the same line) and that the comment above StartAsync stays there alone rather than being copied onto the command.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ExecuteCommand_WithCommentsOnBothStatements_CodeFixKeepsEachCommentWithItsStatement()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        // Check the status first.
                        await {|#0:driver.Session.StatusAsync()|}; // before start
                        // Connect to the browser.
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        // Connect to the browser.
                        await driver.StartAsync("ws://localhost:9222");
                        // Check the status first.
                        await driver.Session.StatusAsync(); // before start
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StatusAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a comment above the command is re-indented along with the command when the command moves into the deeper block holding StartAsync.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ExecuteCommand_WithCommentMovedIntoDeeperBlock_CodeFixReindentsComment()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        // Check the status first.
                        await {|#0:driver.Session.StatusAsync()|};
                        try
                        {
                            await driver.StartAsync("ws://localhost:9222");
                        }
                        finally
                        {
                        }
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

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
                            // Check the status first.
                            await driver.Session.StatusAsync();
                        }
                        finally
                        {
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StatusAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the fix finds the driver and its StartAsync through wrapped receivers, and moves the command
    /// after that StartAsync.
    /// </summary>
    /// <param name="command">The command, through a wrapped receiver.</param>
    /// <param name="start">The statement starting the driver, through a wrapped receiver.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver!.Session.StatusAsync()", "await driver!.StartAsync(\"ws://localhost:9222\");")]
    [InlineData("(driver).Session.StatusAsync()", "await (driver).StartAsync(\"ws://localhost:9222\");")]
    [InlineData("((BiDiDriver)driver).Session.StatusAsync()", "await ((IBiDiDriverLifecycleManager)driver).StartAsync(\"ws://localhost:9222\");")]
    public async Task CommandThroughWrappedReceiver_CodeFixMovesAfterWrappedStartAsync(string command, string start)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver? driver = new();
                        await {|#0:{{command}}|};
                        {{start}}
                    }
                }
            }
            """;

        string fixedCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver? driver = new();
                        {{start}}
                        await {{command}};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the fix finds the driver and its StartAsync through null-conditional receivers.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CommandThroughNullConditionalReceiver_CodeFixMovesAfterNullConditionalStartAsync()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver? driver = new();
                        await (driver?{|#0:.Session.StatusAsync()|} ?? Task.FromResult<StatusCommandResult>(null!));
                        await (driver?.StartAsync("ws://localhost:9222") ?? Task.CompletedTask);
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver? driver = new();
                        await (driver?.StartAsync("ws://localhost:9222") ?? Task.CompletedTask);
                        await (driver?.Session.StatusAsync() ?? Task.FromResult<StatusCommandResult>(null!));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExecuteCommandAsync_ModuleStartAsyncBeforeDriverStartAsync_CodeFixMovesAfterDriverStart()
    {
        // A member reached through the driver may expose a StartAsync of its own, which is a different
        // lifecycle and does not start the driver. The fix must move the command after the driver's own
        // StartAsync, not after the first call that merely shares the name and roots in the driver.
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class Tracer
                {
                    public Task StartAsync(string name) => Task.CompletedTask;
                }

                public class TracingDriver : BiDiDriver
                {
                    public Tracer Tracing { get; } = new Tracer();
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        TracingDriver driver = new TracingDriver();
                        await driver.Tracing.StartAsync("trace");
                        await {|#0:driver.ExecuteCommandAsync(new StatusCommandParameters())|};
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class Tracer
                {
                    public Task StartAsync(string name) => Task.CompletedTask;
                }

                public class TracingDriver : BiDiDriver
                {
                    public Tracer Tracing { get; } = new Tracer();
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        TracingDriver driver = new TracingDriver();
                        await driver.Tracing.StartAsync("trace");
                        await driver.StartAsync("ws://localhost:9222");
                        await driver.ExecuteCommandAsync(new StatusCommandParameters());
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("ExecuteCommandAsync");

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered for a command after StopAsync: the only StartAsync comes before it, and
    /// moving the command there would put it ahead of the locals it reads (CS0841) and of the session's other
    /// work.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NoFixWhenCommandFollowsStopAsync()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string url, CancellationToken cancellationToken)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync(url, cancellationToken);
                        GetTreeCommandResult tree = await driver.BrowsingContext.GetTreeAsync(cancellationToken: cancellationToken);
                        string contextId = tree.ContextTree[0].BrowsingContextId;
                        await driver.StopAsync(cancellationToken);
                        await driver.BrowsingContext.CloseAsync(new CloseCommandParameters(contextId), cancellationToken: cancellationToken);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered where moving the command would change which configuration compiles it, leave a read
    /// of a variable it assigns or declares ahead of it, or change the value of a variable it reads.
    /// </summary>
    /// <param name="statements">The statements before the start.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("\n#if true\nawait driver.Session.StatusAsync();\n#endif\n")]
    [InlineData("StatusCommandResult status; status = await driver.Session.StatusAsync(); Console.WriteLine(status);")]
    [InlineData("StatusCommandResult status; int count; (status, count) = (await driver.Session.StatusAsync(), 1); Console.WriteLine(status);")]
    [InlineData("(StatusCommandResult status, int count) = (await driver.Session.StatusAsync(), 1); Console.WriteLine(status);")]
    [InlineData("Read(await driver.Session.StatusAsync(), out string message); Console.WriteLine(message);")]
    [InlineData("string message; Read(await driver.Session.StatusAsync(), out message); Console.WriteLine(message);")]
    [InlineData("StatusCommandParameters parameters = new(); await driver.Session.StatusAsync(parameters); parameters = new();")]
    [InlineData("StatusCommandParameters parameters = new(); await driver.Session.StatusAsync(parameters); Replace(ref parameters);")]
    [InlineData("StatusCommandParameters parameters = new(); int count; await driver.Session.StatusAsync(parameters); (parameters, count) = (new(), 1);")]
    [InlineData("StatusCommandParameters parameters = new(); await driver.Session.StatusAsync(parameters); parameters.AdditionalData[\"x\"] = 1;")]
    [InlineData("await driver.Session.StatusAsync(this.field); this.field.AdditionalData.Clear();")]
    [InlineData("await driver.Session.StatusAsync(this.field); field?.AdditionalData.Clear();")]
    [InlineData("await driver.Session.StatusAsync(base.Inherited); base.Inherited.AdditionalData.Clear();")]
    [InlineData("await driver.Session.StatusAsync(TestClass.Shared); TestClass.Shared.AdditionalData.Clear();")]
    [InlineData("int count = 0; await driver.Session.StatusAsync(Make(count)); count++;")]
    [InlineData("int count = 0; await driver.Session.StatusAsync(Make(count)); --count;")]
    [InlineData("int count = 0; await driver.Session.StatusAsync(Make(count++)); Console.WriteLine(count);")]
    public async Task CodeFix_WhereMovingChangesTheProgram_NotOffered(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestBase
                {
                    protected StatusCommandParameters Inherited { get; } = new();
                }

                public class TestClass : TestBase
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        {{statements}}
                        await driver.StartAsync(url);
                    }

                    private static readonly StatusCommandParameters Shared = new();

                    private readonly StatusCommandParameters field = new();

                    private static StatusCommandParameters Make(int count) => new();

                    private static void Read(StatusCommandResult status, out string message) => message = status.Message;

                    private static void Replace(ref StatusCommandParameters parameters) => parameters = new StatusCommandParameters();
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a command that declares or assigns variables in an expression still moves when every use of them
    /// follows the start.
    /// </summary>
    /// <param name="command">The command, with the reported part marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("(StatusCommandResult status, int count) = (await {|#0:driver.Session.StatusAsync()|}, 1);")]
    [InlineData("status = await {|#0:driver.Session.StatusAsync()|};")]
    public async Task CodeFix_VariablesUsedOnlyAfterTheStart_Moves(string command)
    {
        string declaration = command.StartsWith("status", StringComparison.Ordinal) ? "StatusCommandResult status;" : "int unused;";
        string movedCommand = command.Replace("{|#0:", string.Empty, StringComparison.Ordinal).Replace("|}", string.Empty, StringComparison.Ordinal);
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        {{declaration}}
                        {{command}}
                        Console.WriteLine(url);
                        try
                        {
                            await driver.StartAsync(url);
                            Console.WriteLine(status);
                        }
                        finally
                        {
                            await driver.StopAsync();
                        }
                    }
                }
            }
            """;

        string fixedCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string url)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        {{declaration}}
                        Console.WriteLine(url);
                        try
                        {
                            await driver.StartAsync(url);
                            {{movedCommand}}
                            Console.WriteLine(status);
                        }
                        finally
                        {
                            await driver.StopAsync();
                        }
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered when the driver is started in the command's own statement, which
    /// leaves no statement to move the command after.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NoFixWhenStartAsyncIsInTheCommandsOwnStatement()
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
                        await Task.WhenAll(driver.Session.StatusAsync(), driver.StartAsync("ws://localhost:9222"));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered when the start is written inside the statement of the command, or in the header
    /// of a statement, which leaves no place to move the command to.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("using (Wrap(await driver.Session.StatusAsync())) { await driver.StartAsync(url); }")]
    [InlineData("await driver.Session.StatusAsync(); Task start = driver.StartAsync(url); await start;")]
    [InlineData("await driver.Session.StatusAsync(); using (await WrapAsync(driver.StartAsync(url))) { Console.WriteLine(url); }")]
    public async Task CommandInAStatementThatHoldsTheStart_OffersNoCodeFix(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(string url)
                {
                    BiDiDriver driver = new BiDiDriver();
                    {{statement}}
                }

                private static IDisposable Wrap(object value) => throw new NotImplementedException();

                private static async Task<IDisposable> WrapAsync(Task task)
                {
                    await task;
                    throw new NotImplementedException();
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered when a directive stands between the command and the nested block that holds the
    /// start.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DirectiveBetweenTheCommandAndABlockThatStarts_OffersNoCodeFix()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Script;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task Run(string url)
                {
                    BiDiDriver driver = new BiDiDriver();
                    await driver.Session.StatusAsync();
            #if DEBUG
                    Console.WriteLine();
            #endif
                    try
                    {
                        await driver.StartAsync(url);
                    }
                    finally
                    {
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a statement between the command and the start that assigns a variable the command does not use, and
    /// a command that reads a variable it declares itself, do not prevent the fix.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await driver.Session.StatusAsync();")]
    [InlineData("bool isReady = await driver.Session.StatusAsync() is { IsReady: bool ready } && ready;")]
    [InlineData("await driver.Session.StatusAsync(null, limit, source.Token);")]
    [InlineData("await driver.Session.StatusAsync(sent?.AdditionalData.Count > 0 ? new() : null);")]
    public async Task AssignmentOfAVariableTheCommandDoesNotUse_DoesNotPreventTheFix(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Script;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task Run(string url)
                {
                    int count;
                    TimeSpan limit = TimeSpan.FromSeconds(5);
                    StatusCommandParameters sent = new();
                    StatusCommandParameters unsent = new();
                    using CancellationTokenSource source = new();
                    BiDiDriver driver = new BiDiDriver();
                    BiDiDriver other = new BiDiDriver();
                    {{statement}}
                    count = 1;
                    Console.WriteLine(limit);
                    other.Session.ToString();
                    unsent?.AdditionalData.Clear();
                    await driver.StartAsync(url, source.Token);
                    Console.WriteLine(count);
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains($"await driver.StartAsync(url, source.Token);\n        {statement}", fixedText.ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// Tests that a command on a module obtained from the driver by name moves after the start.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await driver.GetModule<CustomModule>(\"custom\").DoAsync();")]
    [InlineData("await (driver?.GetModule<CustomModule>(\"custom\").DoAsync())!;")]
    public async Task CommandOnModuleFromGetModule_CodeFixMovesAfterStartAsync(string command)
    {
        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider>(CreateGetModuleSource($"{command}\n        await driver.StartAsync(url);"), referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains($"await driver.StartAsync(url);\n        {command}", fixedText.ReplaceLineEndings("\n"));
    }

    private static string CreateGetModuleSource(string statements)
    {
        return $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task TestMethod(string url)
                {
                    BiDiDriver driver = new BiDiDriver();
                    {{statements}}
                }

                private static T GetModule<T>(string name) => default!;
            }

            public class CustomModule : Module
            {
                public CustomModule(IBiDiModuleHost driver) : base(driver) { }

                public override string ModuleName => "custom";

                public Task<StatusCommandResult> DoAsync() => this.Driver.ExecuteCommandAsync(new StatusCommandParameters());
            }
            """;
    }
}
