// <copyright file="BiDiDriver003CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver003 code fix provider.
/// </summary>
public class BiDiDriver003CodeFixProviderTests
{
    /// <summary>
    /// Tests that no fix is offered in a top-level program: the fix rearranges statements of a
    /// method declaration, which does not exist in that context.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterTypeInfoResolver_InTopLevelProgram_NoFixOffered()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using WebDriverBiDi;

            IJsonTypeInfoResolver resolver = JsonTypeInfoResolver.Combine();
            BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
            await driver.StartAsync("ws://localhost:9222");
            {|#0:driver.RegisterTypeInfoResolver(resolver)|};
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyCodeFixTest<BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer, BiDiDriver003_TypeInfoResolverRegistrationAfterStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
            FixedState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a StartAsync whose receiver is not a simple identifier (a driver held in a field
    /// accessed through <c>this</c>) yields no variable name and is not treated as the StartAsync
    /// of the local driver; the fix moves the registration before the matching one.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterTypeInfoResolver_StartAsyncOnFieldReceiverIgnored_CodeFixMovesBeforeMatchingStartAsync()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver other = new BiDiDriver(TimeSpan.FromSeconds(30));

                    public async Task TestMethod(IJsonTypeInfoResolver resolver)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await this.other.StartAsync("ws://otherhost:9222");
                        await driver.StartAsync("ws://localhost:9222");
                        {|#0:driver.RegisterTypeInfoResolver(resolver)|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver other = new BiDiDriver(TimeSpan.FromSeconds(30));

                    public async Task TestMethod(IJsonTypeInfoResolver resolver)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await this.other.StartAsync("ws://otherhost:9222");
                        driver.RegisterTypeInfoResolver(resolver);
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyCodeFixTest<BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer, BiDiDriver003_TypeInfoResolverRegistrationAfterStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix moves RegisterTypeInfoResolver before StartAsync.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterTypeInfoResolver_CodeFixMovesBeforeStartAsync()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(IJsonTypeInfoResolver resolver)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        {|#0:driver.RegisterTypeInfoResolver(resolver)|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(IJsonTypeInfoResolver resolver)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.RegisterTypeInfoResolver(resolver);
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyCodeFixTest<BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer, BiDiDriver003_TypeInfoResolverRegistrationAfterStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a local the registration depends on, declared after the start, moves with it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterTypeInfoResolver_DependingOnLocalDeclaredAfterStart_CodeFixMovesDeclarationToo()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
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
                        IJsonTypeInfoResolver resolver = new DefaultJsonTypeInfoResolver();
                        {|#0:driver.RegisterTypeInfoResolver(resolver)|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        IJsonTypeInfoResolver resolver = new DefaultJsonTypeInfoResolver();
                        driver.RegisterTypeInfoResolver(resolver);
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .WithLocation(0);

        RealAssemblyCodeFixTest<BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer, BiDiDriver003_TypeInfoResolverRegistrationAfterStartCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered for a registration that awaits a command, which needs the started driver.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RegisterTypeInfoResolver_ThatAwaitsACommand_NoFixOffered()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Func<string, IJsonTypeInfoResolver> create)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.StartAsync("ws://localhost:9222");
                        driver.RegisterTypeInfoResolver(create((await driver.Session.StatusAsync()).Message));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer, BiDiDriver003_TypeInfoResolverRegistrationAfterStartCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered when a statement that stays after the start uses a variable the registration
    /// reads, since it may be what fills it.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await driver.StartAsync(url); List<IJsonTypeInfoResolver> resolvers = new(); resolvers.Add(new DefaultJsonTypeInfoResolver()); driver.RegisterTypeInfoResolver(resolvers[0]);")]
    [InlineData("List<IJsonTypeInfoResolver> resolvers = new(); await driver.StartAsync(url); resolvers.Add(new DefaultJsonTypeInfoResolver()); driver.RegisterTypeInfoResolver(resolvers[0]);")]
    [InlineData("await driver.StartAsync(url); List<IJsonTypeInfoResolver> resolvers = new(); IJsonTypeInfoResolver combined = Combine(resolvers); resolvers.Add(new DefaultJsonTypeInfoResolver()); driver.RegisterTypeInfoResolver(combined);")]
    [InlineData("await driver.StartAsync(url); this.resolvers.Add(new DefaultJsonTypeInfoResolver()); driver.RegisterTypeInfoResolver(this.resolvers[0]);")]
    public async Task RegistrationUsingAVariableFilledAfterTheStart_OffersNoCodeFix(string statement)
    {
        string testCode = $$"""
            using System.Collections.Generic;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(string url)
                {
                    BiDiDriver driver = new BiDiDriver();
                    {{statement}}
                }

                private readonly List<IJsonTypeInfoResolver> resolvers = new();

                private static IJsonTypeInfoResolver Combine(List<IJsonTypeInfoResolver> resolvers) => resolvers[0];
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer, BiDiDriver003_TypeInfoResolverRegistrationAfterStartCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a statement between the start and the registration that uses only the driver, and names the
    /// registration also mentions but that are no variables, does not prevent the fix.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StatementBetweenTheStartAndTheRegistrationThatSharesNoVariable_IsLeftInPlace()
    {
        string testCode = """
            using System.Collections.Generic;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(string url)
                {
                    BiDiDriver driver = new BiDiDriver();
                    await driver.StartAsync(url);
                    await driver.Session.StatusAsync();
                    DefaultJsonTypeInfoResolver unrelated = new DefaultJsonTypeInfoResolver();
                    driver.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver());
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer, BiDiDriver003_TypeInfoResolverRegistrationAfterStartCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("await driver.StartAsync(url);\n        await driver.Session.StatusAsync();", fixedText.ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// Tests that a statement between the start and the registration that uses a method and a number the registration
    /// also uses does not prevent the fix, since it cannot change either.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StatementAfterTheStartThatSharesOnlyANumberAndAMethodWithTheRegistration_IsLeftInPlace()
    {
        string testCode = """
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(string url, int kind)
                {
                    BiDiDriver driver = new BiDiDriver();
                    await driver.StartAsync(url);
                    Create(kind);
                    driver.RegisterTypeInfoResolver(Create(kind));
                }

                private static IJsonTypeInfoResolver Create(int kind) => new DefaultJsonTypeInfoResolver();
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer, BiDiDriver003_TypeInfoResolverRegistrationAfterStartCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("await driver.StartAsync(url);\n        Create(kind);", fixedText.ReplaceLineEndings("\n"));
    }
}
