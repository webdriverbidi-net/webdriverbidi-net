// <copyright file="BiDiDriver014AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver014 analyzer that detects parameterless constructor usage when a Reset property is available.
/// </summary>
public class BiDiDriver014AnalyzerTests
{
    /// <summary>
    /// Tests that an expression-bodied method produces no diagnostic: the statement walk sees no
    /// statements in a member without a block body, so the object creation is not examined.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_InExpressionBodiedMethod_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public SetGeolocationOverrideCoordinatesCommandParameters Create() => new SetGeolocationOverrideCoordinatesCommandParameters();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test);
    }

    /// <summary>
    /// Tests that a parameterless constructor of a derived class is reported when the Reset
    /// property is declared on its base class and returns the base type. Uses the real
    /// <c>SetGeolocationOverrideCommandParameters</c> (protected constructor, declares
    /// <c>ResetGeolocationOverride</c> returning the base type) and its derived
    /// <c>SetGeolocationOverrideCoordinatesCommandParameters</c> (public parameterless constructor).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DerivedParameterlessConstructor_WithInheritedResetProperty_ReportsDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        SetGeolocationOverrideCoordinatesCommandParameters parameters = {|#0:new SetGeolocationOverrideCoordinatesCommandParameters()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetGeolocationOverrideCoordinatesCommandParameters", "ResetGeolocationOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test, expected);
    }

    /// <summary>
    /// Tests that an inline parameterless constructor of the derived class passed as an argument
    /// is reported when the Reset property is inherited.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DerivedInlineParameterlessConstructor_WithInheritedResetProperty_ReportsDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.Emulation.SetGeolocationOverrideAsync({|#0:new SetGeolocationOverrideCoordinatesCommandParameters()|});
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetGeolocationOverrideCoordinatesCommandParameters", "ResetGeolocationOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test, expected);
    }

    /// <summary>
    /// Tests that setting a property on the derived instance suppresses the diagnostic, as it does
    /// for classes that declare their own Reset property.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DerivedParameterlessConstructor_WithPropertyAssignment_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        SetGeolocationOverrideCoordinatesCommandParameters parameters = new SetGeolocationOverrideCoordinatesCommandParameters();
                        parameters.Coordinates = new GeolocationCoordinates(0.0, 0.0);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test);
    }

    /// <summary>
    /// Tests that Reset* properties returning a type unrelated to the constructed type (the
    /// property-level sentinel pattern used by SetViewportCommandParameters) are not treated as
    /// command-level reset properties — exercises the base-type walk exhausting without a match.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ResetPropertyReturningUnrelatedType_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void Use(SetViewportCommandParameters parameters) { }

                    public void TestMethod()
                    {
                        SetViewportCommandParameters parameters = new SetViewportCommandParameters();
                        this.Use(new SetViewportCommandParameters());
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test);
    }

    /// <summary>
    /// Tests that parameterless constructor without property assignment reports a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_WithoutPropertyAssignment_ReportsDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // This should trigger BIDI014
                        var parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that parameterless constructor with property assignment does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_WithPropertyAssignment_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // This is correct - no diagnostic
                        var parameters = new SetTimeZoneOverrideCommandParameters();
                        parameters.TimeZone = "America/New_York";
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that using the Reset property directly does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UsingResetProperty_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // This is correct - using the Reset property
                        var parameters = SetTimeZoneOverrideCommandParameters.ResetTimeZoneOverride;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-CommandParameters types are not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonCommandParametersType_NoDiagnostic()
    {
        string test = """
            using System;

            namespace TestApp
            {
                public class CustomParameters
                {
                    public CustomParameters() { }

                    public static CustomParameters Reset => new();

                    public string? Value { get; set; }
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        // This should not trigger BIDI014 (not a CommandParameters type)
                        var parameters = new CustomParameters();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that CommandParameters without a Reset property do not report a diagnostic. Uses the
    /// real <c>NavigateCommandParameters</c>, which takes constructor arguments and has no Reset
    /// property.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CommandParametersWithoutResetProperty_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // This should not trigger BIDI014 (no Reset property)
                        var parameters = new NavigateCommandParameters("myContext", "https://example.com");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that multiple variables are tracked independently.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MultipleVariables_IndependentTracking()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // params1: incorrect usage (no properties set)
                        var params1 = {|#0:new SetTimeZoneOverrideCommandParameters()|};

                        // params2: correct usage (property set)
                        var params2 = new SetTimeZoneOverrideCommandParameters();
                        params2.TimeZone = "America/New_York";

                        // params3: correct usage (using Reset property)
                        var params3 = SetTimeZoneOverrideCommandParameters.ResetTimeZoneOverride;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that populating a property suppresses the diagnostic. The real
    /// <c>SetTimeZoneOverrideCommandParameters.BrowsingContextIds</c> is a get-only list, so it is configured
    /// with <c>Add</c>; the analyzer treats a member call on the tracked variable as configuration.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_WithContextsPopulated_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // This is correct - populating the BrowsingContextIds list
                        var parameters = new SetTimeZoneOverrideCommandParameters();
                        parameters.BrowsingContextIds.Add("context1");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that object initializer syntax is handled correctly (should not report diagnostic).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_WithObjectInitializer_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // This is correct - using object initializer
                        var parameters = new SetTimeZoneOverrideCommandParameters
                        {
                            TimeZone = "America/New_York"
                        };
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that variable without initializer is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task VariableWithoutInitializer_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        SetTimeZoneOverrideCommandParameters parameters;
                        parameters = SetTimeZoneOverrideCommandParameters.ResetTimeZoneOverride;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an inline parameterless constructor used directly as a library command argument reports a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InlineParameterlessConstructor_AsLibraryCommandArgument_ReportsDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        // Inline constructor with no properties, sent straight to the command — should fire BIDI014
                        await driver.Emulation.SetTimeZoneOverrideAsync({|#0:new SetTimeZoneOverrideCommandParameters()|});
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an inline parameterless constructor handed to a method outside the library is not
    /// reported: that method may configure the object, exactly as it may for a variable passed the
    /// same way.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InlineParameterlessConstructor_AsArgumentToMethodOutsideLibrary_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        this.Configure(new SetTimeZoneOverrideCommandParameters());
                    }

                    private void Configure(SetTimeZoneOverrideCommandParameters parameters)
                    {
                        parameters.TimeZone = "UTC";
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test);
    }

    /// <summary>
    /// Tests that an inline parameterless constructor used as an indexer argument is not reported.
    /// An indexer binds to a property rather than a method, so the analyzer cannot tell whether the
    /// object is configured before it is used.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InlineParameterlessConstructor_AsIndexerArgument_NoDiagnostic()
    {
        string test = """
            using System.Collections.Generic;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(Dictionary<SetTimeZoneOverrideCommandParameters, string> names)
                    {
                        _ = names[new SetTimeZoneOverrideCommandParameters()];
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test);
    }

    /// <summary>
    /// Tests that an inline constructor with an object initializer does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InlineConstructor_WithObjectInitializer_AsMethodArgument_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void Execute(SetTimeZoneOverrideCommandParameters p) { }

                    public void TestMethod()
                    {
                        // Inline constructor with object initializer — intent is clear, no diagnostic
                        Execute(new SetTimeZoneOverrideCommandParameters { TimeZone = "America/New_York" });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a parameterless constructor without property assignment reports a diagnostic
    /// for a CommandParameters class that has a list property and a command-level Reset property.
    /// Uses the real <c>SetExtraHeadersCommandParameters</c> (get-only <c>Headers</c> list and
    /// <c>ResetExtraHeaders</c>).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_WithListPropertyAndResetProperty_ReportsDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // Should trigger BIDI014 — no property assignment, and ResetExtraHeaders exists
                        var parameters = {|#0:new SetExtraHeadersCommandParameters()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetExtraHeadersCommandParameters", "ResetExtraHeaders");

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a parameterless constructor with a settable list property assigned via object
    /// initializer does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// This test keeps a hand-written stub rather than the real assembly. It exercises assigning a
    /// list property (with a public setter) through an object initializer, but every real
    /// command-parameters list property that has a Reset sibling (for example
    /// <c>SetExtraHeadersCommandParameters.Headers</c>) is get-only and can only be populated with
    /// <c>Add</c>, so this specific shape cannot be reproduced against the real API. The get-only
    /// population path is covered by <see cref="ParameterlessConstructor_WithCollectionAddCall_NoDiagnostic"/>.
    /// </remarks>
    [Fact]
    public async Task ParameterlessConstructor_WithListPropertyAssignedViaObjectInitializer_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public abstract class CommandParameters
                {
                    [JsonIgnore]
                    public abstract string MethodName { get; }

                    [JsonIgnore]
                    public abstract Type ResponseType { get; }
                }

                public abstract class CommandParameters<T> : CommandParameters
                    where T : CommandResult
                {
                    [JsonIgnore]
                    public override Type ResponseType => typeof(T);
                }

                public class CommandResult { }
            }

            namespace WebDriverBiDi.Network
            {
                using System.Text.Json.Serialization;
                using WebDriverBiDi;

                public class SetExtraHeadersCommandResult : CommandResult { }

                public class SetExtraHeadersCommandParameters : CommandParameters<SetExtraHeadersCommandResult>
                {
                    public static SetExtraHeadersCommandParameters ResetExtraHeaders => new();

                    [JsonIgnore]
                    public override string MethodName => "network.setExtraHeaders";

                    [JsonPropertyName("headers")]
                    [JsonInclude]
                    public List<string> Headers { get; set; } = new List<string>();

                    [JsonPropertyName("contexts")]
                    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
                    public List<string>? BrowsingContextIds { get; set; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi.Network;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        // No diagnostic — Headers assigned via object initializer
                        var parameters = new SetExtraHeadersCommandParameters
                        {
                            Headers = new List<string> { "X-Custom-Header: value" }
                        };
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that property assignment whose left-hand side is not a tracked variable name
    /// does not crash — exercises GetVariableName returning null via the _ => null arm
    /// (line 248) and the variableName == null guard (line 230).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task PropertyAssignment_OnLiteralExpression_DoesNotReportDiagnostic()
    {
        // Assignment to an array element — not a simple identifier or member access,
        // so GetVariableName hits the _ => null arm.
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        SetTimeZoneOverrideCommandParameters[] arr = [new SetTimeZoneOverrideCommandParameters()];
                        // Assignment to array element — GetVariableName hits _ => null
                        arr[0].TimeZone = "America/New_York";
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that property assignment accessed through a chained member access (e.g.
    /// obj.Sub.Prop = x) exercises the MemberAccessExpressionSyntax recursive arm of
    /// GetVariableName (line 247).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task PropertyAssignment_OnChainedMemberAccess_DoesNotReportDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class Holder
                {
                    public SetTimeZoneOverrideCommandParameters Params { get; set; } = new SetTimeZoneOverrideCommandParameters();
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        Holder holder = new Holder();
                        // Chained member access: GetVariableName recurses through MemberAccessExpressionSyntax
                        holder.Params.TimeZone = "America/New_York";
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a CommandParameters type with a parameterless constructor but NO Reset*
    /// static property does not report a diagnostic — exercises GetResetPropertyName
    /// returning null (line 285). Uses the real <c>GetCookiesCommandParameters</c>, which has a
    /// parameterless constructor and no Reset property.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_WithNoResetProperty_DoesNotReportDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Storage;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        GetCookiesCommandParameters p = new GetCookiesCommandParameters();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that assigning to a field (not a property) on a tracked variable does not
    /// mark the variable as having a property assignment — exercises the
    /// symbol is not IPropertySymbol path (line 231).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// This test keeps a hand-written stub rather than the real assembly because the analyzer branch
    /// under test — an assignment to a public <em>field</em> (not a property) on a resettable
    /// command-parameters type — cannot be reproduced against the real API: every real
    /// command-parameters type exposes its data through properties, never public fields.
    /// </remarks>
    [Fact]
    public async Task FieldAssignment_DoesNotMarkVariableAsPropertyAssigned()
    {
        string test = """
            using System;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public abstract class CommandParameters { }

                public class TestParams : CommandParameters
                {
                    public TestParams() { }
                    public static TestParams Reset => new TestParams();
                    public string Field = string.Empty;
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        TestParams p = {|#0:new TestParams()|};
                        // Assignment to a field (not a property) — exercises line 231.
                        p.Field = "value";
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("TestParams", "Reset");

        CSharpAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests the three ways an inline constructor argument is rejected: it takes constructor
    /// arguments, it is not a command-parameters type, or its type exposes no usable static
    /// <c>Reset</c> property. The last case also walks past a public static property whose name does
    /// not begin with "Reset" and one that does but returns a different type.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// This test keeps a hand-written stub rather than the real assembly because it depends on
    /// specially-shaped types to hit specific rejection branches: a command-parameters type that
    /// exposes a public static property whose name does not begin with "Reset" does not exist in the
    /// real API, so that branch of <c>GetResetProperty</c> cannot be reproduced against it.
    /// </remarks>
    [Fact]
    public async Task InlineConstructors_ThatAreNotResettableParameters_DoNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public abstract class CommandParameters
                {
                    public abstract string MethodName { get; }
                }

                public abstract class CommandParameters<T> : CommandParameters
                    where T : CommandResult
                {
                }

                public class CommandResult { }
            }

            namespace WebDriverBiDi.Emulation
            {
                using WebDriverBiDi;

                public class SampleCommandResult : CommandResult { }

                // Requires constructor arguments.
                public class WithArgsCommandParameters : CommandParameters<SampleCommandResult>
                {
                    public WithArgsCommandParameters(string value) { }

                    public static WithArgsCommandParameters ResetValue => new WithArgsCommandParameters("x");

                    public override string MethodName => "emulation.withArgs";
                }

                // A command-parameters type with no usable Reset property.
                public class NoResetCommandParameters : CommandParameters<SampleCommandResult>
                {
                    // Public static, but the name does not begin with "Reset".
                    public static string Label => "label";

                    // Begins with "Reset", but the property type is not the containing type.
                    public static string ResetLabel => "reset";

                    public override string MethodName => "emulation.noReset";
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi.Emulation;

                // Not a command-parameters type at all.
                public class PlainOptions { }

                public class TestClass
                {
                    private static void Consume(object value) { }

                    public void TestMethod()
                    {
                        // Constructor with arguments — skipped.
                        Consume(new WithArgsCommandParameters("x"));

                        // Parameterless, but not a command-parameters type — skipped.
                        Consume(new PlainOptions());

                        // A command-parameters type with no Reset property — skipped.
                        Consume(new NoResetCommandParameters());
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ParameterlessConstructor_WithCollectionAddCall_NoDiagnostic()
    {
        // SetExtraHeadersCommandParameters.Headers is a get-only list; the only way to populate it is
        // parameters.Headers.Add(...). That is genuine configuration, so the parameterless constructor
        // must not be flagged even though there is no 'parameters.X = value' assignment.
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi.Network;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        var parameters = new SetExtraHeadersCommandParameters();
                        parameters.Headers.Add(new Header("name", "value"));

                        // Unrelated statements: a member call on a non-tracked receiver, a bare call,
                        // and a non-invocation expression statement must not affect the tracked
                        // variable's configuration state.
                        System.Console.WriteLine("unrelated");
                        LocalHelper();
                        await Task.CompletedTask;

                        void LocalHelper()
                        {
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test);
    }

    /// <summary>
    /// Tests that a target-typed <c>new()</c> is reported, not only an explicitly named construction.
    /// The library's own reset idiom is written this way, so recognizing only
    /// <c>ObjectCreationExpressionSyntax</c> would miss the shape the rule most needs to see.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task TargetTypedParameterlessConstructor_ReportsDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        SetGeolocationOverrideCoordinatesCommandParameters parameters = {|#0:new()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetGeolocationOverrideCoordinatesCommandParameters", "ResetGeolocationOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test, expected);
    }

    /// <summary>
    /// Tests that a target-typed <c>new()</c> passed inline as an argument is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task TargetTypedParameterlessConstructor_AsArgument_ReportsDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.Emulation.SetTimeZoneOverrideAsync({|#0:new()|});
                    }
                }
            }
            """;

        // The target-typed form binds to the parameter's type; no type name appears in the source.
        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test, expected);
    }

    /// <summary>
    /// Tests that an object handed to a method outside the library before the command is sent is not reported: that method may configure it, which the rule cannot see.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_PassedToUserMethod_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        var parameters = new SetTimeZoneOverrideCommandParameters();
                        Configure(parameters);
                        await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                    }

                    private static void Configure(SetTimeZoneOverrideCommandParameters parameters)
                    {
                        parameters.TimeZone = "UTC";
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that passing the object to the library command that sends it is not configuration, so a bare parameterless construction is still reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_PassedOnlyToLibraryCommand_ReportsDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        var parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                        await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// Tests that an object handed to a call that does not resolve is not reported: the callee may configure it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_PassedToUnresolvedMethod_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var parameters = new SetTimeZoneOverrideCommandParameters();
                        {|CS0103:Configure|}(parameters);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that using the object as an indexer argument, which hands it to nothing that could configure it, does not suppress the report.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_UsedAsIndexerArgument_ReportsDiagnostic()
    {
        string testCode = """
            using System.Collections.Generic;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(Dictionary<object, int> counts)
                    {
                        var parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                        counts[parameters] = 1;
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// Tests that a parameters object handed to code this method cannot see, other than by passing it as an argument,
    /// is not reported: returned to a caller that configures it, stored in a field, placed in a collection, or
    /// aliased to another variable that configures it.
    /// </summary>
    /// <param name="handOff">The statements that hand the object on.</param>
    /// <param name="returnType">The method's return type.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("return parameters;", "SetTimeZoneOverrideCommandParameters")]
    [InlineData("this.pending = parameters;", "void")]
    [InlineData("SetTimeZoneOverrideCommandParameters[] batch = [parameters];", "void")]
    [InlineData("SetTimeZoneOverrideCommandParameters alias = parameters; alias.TimeZone = \"UTC\";", "void")]
    public async Task ParameterlessConstructor_HandedToOtherCodeOtherThanAsArgument_NoDiagnostic(string handOff, string returnType)
    {
        string test = $$"""
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    private SetTimeZoneOverrideCommandParameters? pending;

                    public {{returnType}} CreateParameters()
                    {
                        SetTimeZoneOverrideCommandParameters parameters = new();
                        {{handOff}}
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that populating the get-only <c>AdditionalData</c> dictionary through its indexer
    /// suppresses the diagnostic, as the equivalent <c>Add</c> call does. The reference states that
    /// assigning a property or calling a method on the object counts as configuring it, and an
    /// indexer assignment was previously ignored because its left side is an element access.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_WithAdditionalDataSetThroughIndexer_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var parameters = new SetTimeZoneOverrideCommandParameters();
                        parameters.AdditionalData["vendor:key"] = 1;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an indexer assignment on a list-valued property is likewise treated as configuration,
    /// so the element access handling is not special to the extension dictionary.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_WithListPropertySetThroughIndexer_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var parameters = new SetTimeZoneOverrideCommandParameters();
                        parameters.BrowsingContextIds[0] = "context1";
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an indexer assignment on an untracked variable does not suppress the diagnostic for a
    /// tracked one, so the element access handling is scoped to the object it configures.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructor_WithIndexerAssignmentOnOtherVariable_ReportsDiagnostic()
    {
        string test = """
            using System.Collections.Generic;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var other = new Dictionary<string, int>();
                        var parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                        other["key"] = 1;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ParameterlessConstructor_ConfiguredThroughMembers_NoDiagnostic()
    {
        // A method called through a member in a lambda, a member's method taken as a method group, a member passed on,
        // a member assigned by deconstruction, and a member assigned inside a larger expression all configure it.
        string test = """
            using System.Collections.Generic;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(List<string> ids)
                    {
                        var lambda = new SetTimeZoneOverrideCommandParameters();
                        ids.ForEach(id => lambda.BrowsingContextIds.Add(id));

                        var grouped = new SetTimeZoneOverrideCommandParameters();
                        ids.ForEach(grouped.BrowsingContextIds.Add);

                        var passed = new SetTimeZoneOverrideCommandParameters();
                        Fill(passed.BrowsingContextIds);

                        var deconstructed = new SetTimeZoneOverrideCommandParameters();
                        (deconstructed.TimeZone, _) = ("UTC", 0);

                        var chained = new SetTimeZoneOverrideCommandParameters();
                        string? zone = chained.TimeZone = "UTC";
                    }

                    private static void Fill(List<string> contexts) => contexts.Add("context");
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test);
    }

    [Fact]
    public async Task ParameterlessConstructor_MemberOnlyRead_ReportsWarning()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public int TestMethod()
                    {
                        var parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                        string? zone = parameters.TimeZone;
                        if (parameters.BrowsingContextIds.Count > 0)
                        {
                            zone = null;
                        }

                        return parameters.BrowsingContextIds.Count;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(
            test,
            new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride"));
    }


    [Fact]
    public async Task ParameterlessConstructor_OfSubclassWhoseBaseResetReturnsTheBase_NoDiagnostic()
    {
        // A subclass may be configured by its own constructor and is not what its base's reset property returns, so
        // the property cannot stand in for it.
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class LocalTimeZoneParameters : SetTimeZoneOverrideCommandParameters
                {
                    public int Extra;

                    public LocalTimeZoneParameters()
                    {
                        this.TimeZone = "Europe/London";
                    }
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        LocalTimeZoneParameters parameters = new LocalTimeZoneParameters();
                        parameters.Extra = 1;
                        await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        await driver.Emulation.SetTimeZoneOverrideAsync(new LocalTimeZoneParameters());

                        SetTimeZoneOverrideCommandParameters widened = new LocalTimeZoneParameters();
                        await driver.Emulation.SetTimeZoneOverrideAsync(widened);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test);
    }

    [Fact]
    public async Task ParameterlessConstructor_ConfiguredThroughWrappedReceiver_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        var forgiven = new SetTimeZoneOverrideCommandParameters();
                        forgiven!.TimeZone = "UTC";
                        await driver.Emulation.SetTimeZoneOverrideAsync(forgiven);

                        var parenthesized = new SetTimeZoneOverrideCommandParameters();
                        (parenthesized).TimeZone = "UTC";
                        await driver.Emulation.SetTimeZoneOverrideAsync(parenthesized);

                        var member = new SetTimeZoneOverrideCommandParameters();
                        member.BrowsingContextIds!.Add("context");
                        await driver.Emulation.SetTimeZoneOverrideAsync(member);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test);
    }

    [Fact]
    public async Task ParameterlessConstructor_WrappedButNotConfigured_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        var parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                        string? zone = (parameters!).TimeZone;
                        await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(
            test,
            new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride"));
    }


    [Fact]
    public async Task ParameterlessConstructor_ConfiguredUnderAnotherNameOrConditionally_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, bool flag)
                    {
                        var chosen = new SetTimeZoneOverrideCommandParameters();
                        (flag ? chosen : chosen).TimeZone = "UTC";
                        await driver.Emulation.SetTimeZoneOverrideAsync(chosen);

                        var cast = new SetTimeZoneOverrideCommandParameters();
                        ((SetTimeZoneOverrideCommandParameters)cast).TimeZone = "UTC";
                        await driver.Emulation.SetTimeZoneOverrideAsync(cast);

                        var matched = new SetTimeZoneOverrideCommandParameters();
                        if (matched is { } alias)
                        {
                            alias.TimeZone = "UTC";
                        }

                        await driver.Emulation.SetTimeZoneOverrideAsync(matched);

                        var assigned = new SetTimeZoneOverrideCommandParameters();
                        assigned?.TimeZone = "UTC";
                        await driver.Emulation.SetTimeZoneOverrideAsync(assigned!);

                        var called = new SetTimeZoneOverrideCommandParameters();
                        called?.BrowsingContextIds.Add("context");
                        await driver.Emulation.SetTimeZoneOverrideAsync(called!);

                        var nested = new SetTimeZoneOverrideCommandParameters();
                        nested?.BrowsingContextIds?.Add("context");
                        await driver.Emulation.SetTimeZoneOverrideAsync(nested!);
                    }

                    public void RefAlias()
                    {
                        var referenced = new SetTimeZoneOverrideCommandParameters();
                        ref SetTimeZoneOverrideCommandParameters alias = ref referenced;
                        alias.TimeZone = "UTC";
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(test);
    }

    [Fact]
    public async Task ParameterlessConstructor_OnlyTestedOrReadConditionally_ReportsWarning()
    {
        string test = """
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public string? TestMethod()
                    {
                        var tested = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                        if (tested is null)
                        {
                            return null;
                        }

                        var read = {|#1:new SetTimeZoneOverrideCommandParameters()|};
                        return read?.TimeZone;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(
            test,
            new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride"),
            new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(1).WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride"));
    }

    /// <summary>
    /// Tests that a parameters object handed on under any wrapper an expression can be written under is not reported,
    /// because the code that receives it may configure it.
    /// </summary>
    /// <param name="returnType">The method's return type.</param>
    /// <param name="handOff">The statements that hand the object on.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("void", "Configure(parameters!);")]
    [InlineData("void", "Configure((parameters));")]
    [InlineData("void", "Configure((SetTimeZoneOverrideCommandParameters)parameters);")]
    [InlineData("void", "ConfigureFirst((parameters, 1));")]
    [InlineData("void", "Func<SetTimeZoneOverrideCommandParameters> get = () => parameters; get().TimeZone = \"UTC\";")]
    [InlineData("void", "SetTimeZoneOverrideCommandParameters Get() => parameters; Get().TimeZone = \"UTC\";")]
    [InlineData("void", "var holder = new { parameters }; holder.parameters.TimeZone = \"UTC\";")]
    [InlineData("object?", "return flag switch { true => parameters, _ => null };")]
    [InlineData("object", "return other ?? parameters;")]
    [InlineData("object?", "return parameters as object;")]
    public async Task ParameterlessConstructor_HandedOnThroughWrapper_NoDiagnostic(string returnType, string handOff)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(CreateWrapperSource(
            returnType,
            $"SetTimeZoneOverrideCommandParameters parameters = new(); {handOff}"));
    }

    /// <summary>
    /// Tests that an unconfigured object is reported when it is created or sent under a wrapper.
    /// </summary>
    /// <param name="statements">The statements, with the creation marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("_ = driver.Emulation.SetTimeZoneOverrideAsync(({|#0:new SetTimeZoneOverrideCommandParameters()|}));")]
    [InlineData("SetTimeZoneOverrideCommandParameters parameters = ({|#0:new SetTimeZoneOverrideCommandParameters()|}); _ = driver.Emulation.SetTimeZoneOverrideAsync(parameters);")]
    [InlineData("SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|}; _ = driver.Emulation.SetTimeZoneOverrideAsync((parameters!));")]
    public async Task ParameterlessConstructor_CreatedOrSentUnderWrapper_ReportsWarning(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(
            CreateWrapperSource("void", statements),
            new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride"));
    }

    private static string CreateWrapperSource(string returnType, string statements)
    {
        return $$"""
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public {{returnType}} TestMethod(BiDiDriver driver, bool flag, object? other)
                    {
                        {{statements}}
                    }

                    private static void Configure(SetTimeZoneOverrideCommandParameters target) => target.TimeZone = "UTC";

                    private static void ConfigureFirst((SetTimeZoneOverrideCommandParameters, int) pair) => pair.Item1.TimeZone = "UTC";
                }
            }
            """;
    }

    /// <summary>
    /// Tests that configuring one object does not hide that another variable of the same name is sent without its
    /// value.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Variable_WhenLaterVariableOfSameNameIsConfigured_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        {
                            SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }

                        {
                            SetTimeZoneOverrideCommandParameters parameters = new SetTimeZoneOverrideCommandParameters();
                            parameters.TimeZone = "Etc/UTC";
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that configuring one object does not hide that another variable of the same name is sent without its
    /// value.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Variable_WhenEarlierVariableOfSameNameIsConfigured_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        {
                            SetTimeZoneOverrideCommandParameters parameters = new SetTimeZoneOverrideCommandParameters();
                            parameters.TimeZone = "Etc/UTC";
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }

                        {
                            SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that handing a variable to other code does not hide a mistake made with another variable of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Variable_WhenLaterVariableOfSameNameIsHandedOn_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        {
                            SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }

                        {
                            SetTimeZoneOverrideCommandParameters parameters = new SetTimeZoneOverrideCommandParameters();
                            object holder = parameters;
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that handing a variable to other code does not hide a mistake made with another variable of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Variable_WhenEarlierVariableOfSameNameIsHandedOn_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        {
                            SetTimeZoneOverrideCommandParameters parameters = new SetTimeZoneOverrideCommandParameters();
                            object holder = parameters;
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }

                        {
                            SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that handing a variable to other code does not hide a mistake made with another variable of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Variable_WhenLaterVariableOfSameNameIsPassedOutsideLibrary_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        {
                            SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }

                        {
                            SetTimeZoneOverrideCommandParameters parameters = new SetTimeZoneOverrideCommandParameters();
                            await UseAsync(parameters);
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that handing a variable to other code does not hide a mistake made with another variable of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Variable_WhenEarlierVariableOfSameNameIsPassedOutsideLibrary_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        {
                            SetTimeZoneOverrideCommandParameters parameters = new SetTimeZoneOverrideCommandParameters();
                            await UseAsync(parameters);
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }

                        {
                            SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
                            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a construction in a top-level program is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParameterlessConstructorInTopLevelProgram_ReportsDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            BiDiDriver driver = new BiDiDriver();
            SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|};
            await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
            """;

        RealAssemblyAnalyzerTest<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(new Microsoft.CodeAnalysis.Testing.DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests what counts as configuring the parameters: an initializer that sets something, or an assignment to a member, but not a read.
    /// </summary>
    /// <param name="statement">The statement under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await driver.Emulation.SetTimeZoneOverrideAsync(new SetTimeZoneOverrideCommandParameters() { TimeZone = \"UTC\" });")]
    [InlineData("await driver.Emulation.SetTimeZoneOverrideAsync({|#0:new SetTimeZoneOverrideCommandParameters() { }|});")]
    [InlineData("SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters() { }|}; await driver.Emulation.SetTimeZoneOverrideAsync(parameters);")]
    [InlineData("SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|}; string? read = null; read = parameters.TimeZone; await driver.Emulation.SetTimeZoneOverrideAsync(parameters);")]
    [InlineData("SetTimeZoneOverrideCommandParameters parameters = {|#0:new SetTimeZoneOverrideCommandParameters()|}; bool isUnset = parameters.BrowsingContextIds is null; await driver.Emulation.SetTimeZoneOverrideAsync(parameters);")]
    [InlineData("SetTimeZoneOverrideCommandParameters parameters = new SetTimeZoneOverrideCommandParameters(); ref SetTimeZoneOverrideCommandParameters alias = ref parameters; alias.TimeZone = \"UTC\"; await driver.Emulation.SetTimeZoneOverrideAsync(parameters);")]
    public async Task ParametersThatAreConfiguredOrNot_ReportedOnlyWhereNothingIsSet(string statement)
    {
        string testCode = $$"""
            #nullable enable
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver)
                {
                    {{statement}}
                }
            }
            """;

        DiagnosticResult[] expected = statement.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("SetTimeZoneOverrideCommandParameters", "ResetTimeZoneOverride")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that only a public static property named for a reset is suggested.
    /// </summary>
    /// <param name="statement">The statement under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await driver.Emulation.SetTimeZoneOverrideAsync({|#0:new UsableParameters()|});")]
    [InlineData("await driver.Emulation.SetTimeZoneOverrideAsync(new HiddenParameters());")]
    [InlineData("await driver.Emulation.SetTimeZoneOverrideAsync(new InstanceParameters());")]
    [InlineData("await driver.Emulation.SetTimeZoneOverrideAsync(new DefaultParameters());")]
    public async Task CustomParameters_ReportedOnlyWithAPublicStaticResetProperty(string statement)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Emulation;

            public class UsableParameters : SetTimeZoneOverrideCommandParameters
            {
                public static UsableParameters ResetUsable => new UsableParameters();
            }

            public class HiddenParameters : SetTimeZoneOverrideCommandParameters
            {
                internal static HiddenParameters ResetHidden => new HiddenParameters();
            }

            public class InstanceParameters : SetTimeZoneOverrideCommandParameters
            {
                public InstanceParameters ResetInstance => this;
            }

            public class DefaultParameters : SetTimeZoneOverrideCommandParameters
            {
                public static DefaultParameters Default => new DefaultParameters();
            }

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver)
                {
                    {{statement}}
                }
            }
            """;

        DiagnosticResult[] expected = statement.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("UsableParameters", "ResetUsable")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer>(testCode, expected);
    }
}
