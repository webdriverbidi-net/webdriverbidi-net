// <copyright file="BiDiDriver012_StopAsyncBeforeDisposeAsyncAnalyzer.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Analyzer that suggests calling StopAsync before DisposeAsync on BiDiDriver (BIDI012), and
/// warns when a Collect error behavior makes the omission discard errors (BIDI043).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver012_StopAsyncBeforeDisposeAsyncAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI012";

    /// <summary>
    /// The diagnostic ID reported instead of <see cref="DiagnosticId"/> when the method also sets a
    /// <c>TransportErrorBehavior</c> to <c>Collect</c>.
    /// </summary>
    public const string CollectModeDiagnosticId = "BIDI043";

    private const string Category = "Design";

    private const string CollectModeCategory = "Reliability";

    private static readonly LocalizableString Title = "Call StopAsync before DisposeAsync";

    private static readonly LocalizableString MessageFormat = "Consider calling StopAsync on '{0}' before calling DisposeAsync for cleaner shutdown";

    private static readonly LocalizableString Description = "While DisposeAsync internally calls StopAsync, explicitly calling StopAsync before DisposeAsync provides better error handling and distinguishes intentional shutdown from disposal errors.";

    private static readonly LocalizableString CollectModeTitle = "Call StopAsync before DisposeAsync when errors are collected";

    private static readonly LocalizableString CollectModeDescription = "When any TransportErrorBehavior is set to Collect, the collected errors are thrown only by StopAsync; DisposeAsync catches, logs, and discards them.";

    private static readonly LocalizableString CollectModeMessageFormat = "Call StopAsync on '{0}' before calling DisposeAsync; a TransportErrorBehavior is set to Collect, and DisposeAsync discards collected errors without throwing them";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi012");

    private static readonly DiagnosticDescriptor CollectModeRule = new(
        CollectModeDiagnosticId,
        CollectModeTitle,
        CollectModeMessageFormat,
        CollectModeCategory,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: CollectModeDescription,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi043");

    /// <summary>
    /// The key of the diagnostic property that marks a diagnostic reported on an <c>await using</c>
    /// declaration or statement rather than on a <c>DisposeAsync()</c> invocation.
    /// </summary>
    public const string FormPropertyName = "Form";

    /// <summary>
    /// The value of the <see cref="FormPropertyName"/> property for the <c>await using</c> form.
    /// </summary>
    public const string AwaitUsingFormValue = "AwaitUsing";

    private static readonly string[] ErrorBehaviorPropertyNames =
    [
        "EventHandlerExceptionBehavior",
        "ProtocolErrorBehavior",
        "UnknownMessageBehavior",
        "UnexpectedErrorBehavior",
    ];

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule, CollectModeRule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeMethod, AnalyzerSymbolHelpers.ExecutableBodyKinds);
    }

    private static void AnalyzeMethod(SyntaxNodeAnalysisContext context)
    {
        // Computed lazily: only needed once a DisposeAsync call without a preceding StopAsync is found.
        bool? hasCollectBehaviorAssignment = null;

        foreach (InvocationExpressionSyntax disposeAsyncCall in AnalyzerSymbolHelpers.GetBodyDescendantNodes(context.Node).OfType<InvocationExpressionSyntax>())
        {
            // Get the variable on which DisposeAsync is called.
            if (GetDisposedDriver(disposeAsyncCall, context.SemanticModel) is not { } receiver
                || GetReceiverVariable(receiver, context.SemanticModel) is not { } driverVariable)
            {
                continue;
            }

            // Check if StopAsync was called on the same variable before DisposeAsync
            bool hasStopAsyncBefore = HasStopAsyncBefore(context.Node, driverVariable, disposeAsyncCall, context.SemanticModel);

            if (!hasStopAsyncBefore)
            {
                hasCollectBehaviorAssignment ??= HasCollectBehaviorAssignment(context.Node, context.SemanticModel);
                Diagnostic diagnostic = hasCollectBehaviorAssignment.Value
                    ? Diagnostic.Create(CollectModeRule, disposeAsyncCall.GetLocation(), driverVariable.Name)
                    : Diagnostic.Create(Rule, disposeAsyncCall.GetLocation(), driverVariable.Name);
                context.ReportDiagnostic(diagnostic);
            }
        }

        // The `await using` forms dispose the driver implicitly at the end of the enclosing
        // scope, so there is no DisposeAsync() invocation to find. A StopAsync() anywhere later
        // in that scope runs before the implicit disposal and counts as "before".
        foreach (AwaitUsingDriver driver in GetAwaitUsingDrivers(context.Node, context.SemanticModel))
        {
            if (!ContainsStopAsync(driver.Scope, driver.Variable, context.SemanticModel))
            {
                hasCollectBehaviorAssignment ??= HasCollectBehaviorAssignment(context.Node, context.SemanticModel);
                ImmutableDictionary<string, string?> properties = ImmutableDictionary<string, string?>.Empty.Add(FormPropertyName, AwaitUsingFormValue);
                Diagnostic diagnostic = hasCollectBehaviorAssignment.Value
                    ? Diagnostic.Create(CollectModeRule, driver.Location, properties, driver.VariableName)
                    : Diagnostic.Create(Rule, driver.Location, properties, driver.VariableName);
                context.ReportDiagnostic(diagnostic);
            }
        }
    }

    /// <summary>
    /// Finds every driver that is disposed implicitly by an <c>await using</c> declaration
    /// (<c>await using var driver = ...;</c>) or an <c>await using</c> statement
    /// (<c>await using (driver) { ... }</c>), together with the statements that run before the
    /// implicit disposal.
    /// </summary>
    /// <param name="node">The executable body being analyzed.</param>
    /// <param name="semanticModel">The semantic model for the method.</param>
    /// <returns>The location to report, the driver variable name, and the statements in scope for each driver.</returns>
    private static IEnumerable<AwaitUsingDriver> GetAwaitUsingDrivers(
        SyntaxNode node,
        SemanticModel semanticModel)
    {
        foreach (LocalDeclarationStatementSyntax declaration in AnalyzerSymbolHelpers.GetBodyDescendantNodes(node).OfType<LocalDeclarationStatementSyntax>())
        {
            if (declaration.AwaitKeyword.IsKind(SyntaxKind.None) || declaration.UsingKeyword.IsKind(SyntaxKind.None))
            {
                continue;
            }

            // A using declaration is only permitted directly inside a block, or as a top-level
            // statement (CS8647 otherwise), and the implicit disposal happens at the end of that
            // block or program, so every statement after the declaration in it runs before the
            // disposal. Code that violates the placement rule has no well-defined scope and is
            // skipped.
            IEnumerable<StatementSyntax>? scope = declaration.Parent switch
            {
                BlockSyntax block => block.Statements.SkipWhile(s => s != declaration).Skip(1),
                GlobalStatementSyntax { Parent: CompilationUnitSyntax compilationUnit } => AnalyzerSymbolHelpers.GetTopLevelStatements(compilationUnit).SkipWhile(s => s != declaration).Skip(1),
                _ => null,
            };

            if (scope is null)
            {
                continue;
            }

            foreach (AwaitUsingDriver driver in GetDeclaredDrivers(declaration.Declaration, scope, semanticModel))
            {
                yield return driver;
            }
        }

        foreach (UsingStatementSyntax usingStatement in AnalyzerSymbolHelpers.GetBodyDescendantNodes(node).OfType<UsingStatementSyntax>())
        {
            if (usingStatement.AwaitKeyword.IsKind(SyntaxKind.None))
            {
                continue;
            }

            // A using statement without a declaration has an expression.
            if (usingStatement.Declaration is not null)
            {
                foreach (AwaitUsingDriver driver in GetDeclaredDrivers(usingStatement.Declaration, [usingStatement.Statement], semanticModel))
                {
                    yield return driver;
                }
            }
            else if (GetExistingDriver(usingStatement.Expression!, [usingStatement.Statement], semanticModel) is { } existingDriver)
            {
                yield return existingDriver;
            }
        }
    }

    /// <summary>
    /// Finds the drivers an <c>await using</c> declaration disposes: the ones it declares, or the existing one whose
    /// <c>ConfigureAwait</c> result it declares.
    /// </summary>
    /// <param name="declaration">The declaration.</param>
    /// <param name="scope">The statements that run before the implicit disposal.</param>
    /// <param name="semanticModel">The semantic model for the declaration.</param>
    /// <returns>The drivers.</returns>
    private static IEnumerable<AwaitUsingDriver> GetDeclaredDrivers(VariableDeclarationSyntax declaration, IEnumerable<StatementSyntax> scope, SemanticModel semanticModel)
    {
        // The declared type covers both explicitly typed and `var` declarations.
        if (IsLifecycleManagerType(semanticModel.GetTypeInfo(declaration.Type).Type))
        {
            return declaration.Variables.Select(declarator =>
                new AwaitUsingDriver(declarator.Identifier.GetLocation(), declarator.Identifier.ValueText, semanticModel.GetDeclaredSymbol(declarator), scope));
        }

        return declaration.Variables
            .Select(declarator => declarator.Initializer)
            .OfType<EqualsValueClauseSyntax>()
            .Select(initializer => GetExistingDriver(initializer.Value, scope, semanticModel))
            .OfType<AwaitUsingDriver>();
    }

    private static AwaitUsingDriver? GetExistingDriver(ExpressionSyntax resource, IEnumerable<StatementSyntax> scope, SemanticModel semanticModel)
    {
        ExpressionSyntax driver = AnalyzerSymbolHelpers.UnwrapConfigureAwait(resource);
        return GetReceiverVariable(driver, semanticModel) is { } variable && IsLifecycleManagerType(semanticModel.GetTypeInfo(driver).Type)
            ? new AwaitUsingDriver(driver.GetLocation(), variable.Name, variable, scope)
            : null;
    }

    private static bool ContainsStopAsync(IEnumerable<StatementSyntax> statements, ISymbol? variable, SemanticModel semanticModel)
    {
        return statements.Any(s => s.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Any(invocation => IsStopAsyncOn(invocation, variable, semanticModel)));
    }

    /// <summary>
    /// Determines whether an invocation is <c>StopAsync()</c> on the given driver.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <param name="variable">The variable holding the driver.</param>
    /// <param name="semanticModel">The semantic model for the invocation.</param>
    /// <returns><see langword="true"/> if the invocation stops the driver; otherwise <see langword="false"/>.</returns>
    private static bool IsStopAsyncOn(InvocationExpressionSyntax invocation, ISymbol? variable, SemanticModel semanticModel)
    {
        return GetReceiverOf(invocation, "StopAsync") is { } receiver && MayBeDriver(receiver, variable, semanticModel);
    }

    /// <summary>
    /// Gets the receiver of a call of the named method, written <c>receiver.Method()</c> or <c>receiver?.Method()</c>.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <param name="methodName">The name of the method.</param>
    /// <returns>The receiver, or <see langword="null"/> when the invocation calls something else.</returns>
    private static ExpressionSyntax? GetReceiverOf(InvocationExpressionSyntax invocation, string methodName)
    {
        return invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess when memberAccess.Name.Identifier.ValueText == methodName => memberAccess.Expression,

            // A member binding always sits inside the conditional access that supplies its receiver.
            MemberBindingExpressionSyntax memberBinding when memberBinding.Name.Identifier.ValueText == methodName => memberBinding.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()!.Expression,
            _ => null,
        };
    }

    /// <summary>
    /// Determines whether a receiver is the given driver, or an expression that may choose it
    /// (<c>(useFirst ? driver : other).StopAsync()</c>).
    /// </summary>
    /// <param name="receiver">The receiver expression.</param>
    /// <param name="variable">The variable holding the driver.</param>
    /// <param name="semanticModel">The semantic model for the invocation.</param>
    /// <returns><see langword="true"/> if the receiver may be the driver; otherwise <see langword="false"/>.</returns>
    private static bool MayBeDriver(ExpressionSyntax receiver, ISymbol? variable, SemanticModel semanticModel)
    {
        return AnalyzerSymbolHelpers.Unwrap(receiver) switch
        {
            ConditionalExpressionSyntax conditional => MayBeDriver(conditional.WhenTrue, variable, semanticModel) || MayBeDriver(conditional.WhenFalse, variable, semanticModel),
            SwitchExpressionSyntax switchExpression => switchExpression.Arms.Any(arm => MayBeDriver(arm.Expression, variable, semanticModel)),

            // driver ?? other, or driver as IBiDiDriverLifecycleManager, whose right operand is a type.
            BinaryExpressionSyntax binary => MayBeDriver(binary.Left, variable, semanticModel) || MayBeDriver(binary.Right, variable, semanticModel),
            _ => SymbolEqualityComparer.Default.Equals(GetReceiverVariable(receiver, semanticModel), variable),
        };
    }

    /// <summary>
    /// Determines whether a type has the driver's lifecycle, and so a <c>StopAsync</c> to call before disposal:
    /// <c>BiDiDriver</c>, a type deriving from it, or one implementing <c>IBiDiDriverLifecycleManager</c>.
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> if the type can be stopped; otherwise <see langword="false"/>.</returns>
    private static bool IsLifecycleManagerType(ITypeSymbol? type)
    {
        return AnalyzerSymbolHelpers.HasTypeOrBaseOrInterface(type, "BiDiDriver", "IBiDiDriverLifecycleManager");
    }

    /// <summary>
    /// Gets the variable a driver receiver names: the same one for <c>driver</c> and
    /// <c>this.driver</c>, so a field that is stopped and disposed through <c>this.</c> (the spelling
    /// StyleCop's SA1101 enforces) is correlated the same way a local is. A null-forgiving operator, parentheses or a
    /// cast (<c>this.driver!</c>, <c>((IBiDiDriverLifecycleManager)driver)</c>) names the same driver.
    /// </summary>
    /// <param name="receiver">The receiver expression.</param>
    /// <param name="semanticModel">The semantic model for the receiver.</param>
    /// <returns>The variable, or <see langword="null"/> when the receiver is neither a simple identifier nor a <c>this.</c> member.</returns>
    private static ISymbol? GetReceiverVariable(ExpressionSyntax receiver, SemanticModel semanticModel)
    {
        return AnalyzerSymbolHelpers.Unwrap(receiver) switch
        {
            IdentifierNameSyntax identifier => semanticModel.GetSymbolInfo(identifier).Symbol,
            MemberAccessExpressionSyntax memberAccess when AnalyzerSymbolHelpers.Unwrap(memberAccess.Expression) is ThisExpressionSyntax => semanticModel.GetSymbolInfo(memberAccess).Symbol,
            _ => null,
        };
    }

    /// <summary>
    /// Determines whether the method assigns <c>TransportErrorBehavior.Collect</c> to any of the
    /// four error-behavior properties, on any receiver (a <c>BiDiDriver</c>, a <c>Transport</c>, or
    /// an object initializer for either), so that the diagnostic can explain the consequence of
    /// disposing without stopping.
    /// </summary>
    /// <param name="node">The executable body being analyzed.</param>
    /// <param name="semanticModel">The semantic model for the method.</param>
    /// <returns><see langword="true"/> if a <c>Collect</c> assignment is present; otherwise <see langword="false"/>.</returns>
    private static bool HasCollectBehaviorAssignment(SyntaxNode node, SemanticModel semanticModel)
    {
        foreach (AssignmentExpressionSyntax assignment in AnalyzerSymbolHelpers.GetBodyDescendantNodes(node).OfType<AssignmentExpressionSyntax>())
        {
            if (!IsErrorBehaviorProperty(AnalyzerSymbolHelpers.Unwrap(assignment.Left)))
            {
                continue;
            }

            if (semanticModel.GetSymbolInfo(assignment.Right).Symbol is IFieldSymbol { Name: "Collect" } field
                && AnalyzerSymbolHelpers.IsLibraryTypeNamed(field.ContainingType, "TransportErrorBehavior"))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsErrorBehaviorProperty(ExpressionSyntax assignmentTarget)
    {
        // Handles both `driver.ProtocolErrorBehavior = ...` (member access) and the object
        // initializer form `new Transport(connection) { ProtocolErrorBehavior = ... }` (identifier).
        string? propertyName = assignmentTarget switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            _ => null,
        };

        return propertyName is not null && ErrorBehaviorPropertyNames.Contains(propertyName);
    }

    /// <summary>
    /// Gets the driver a call disposes.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <param name="semanticModel">The semantic model for the invocation.</param>
    /// <returns>The receiver, or <see langword="null"/> when the call is not a driver's <c>DisposeAsync()</c>.</returns>
    private static ExpressionSyntax? GetDisposedDriver(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        return GetReceiverOf(invocation, "DisposeAsync") is { } receiver
            && IsLifecycleManagerType(semanticModel.GetTypeInfo(receiver).Type)
            && semanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol method
            && AnalyzerSymbolHelpers.IsLibraryOperation(method)
            ? receiver
            : null;
    }

    private static bool HasStopAsyncBefore(
        SyntaxNode node,
        ISymbol variable,
        InvocationExpressionSyntax disposeAsyncCall,
        SemanticModel semanticModel)
    {
        // A StopAsync earlier in any enclosing statement list runs first. A switch section is a statement
        // list without a block, so it counts in its own right.
        //
        // A DisposeAsync inside a finally clause runs after the associated try block, so a
        // StopAsync anywhere in that try block executes before it even though the two calls
        // share no containing block. A StopAsync that appears only in a catch block is
        // deliberately not counted: it runs only on the exceptional path, so the normal path
        // would still dispose a driver that was never stopped.
        for (SyntaxNode? ancestor = disposeAsyncCall.Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (!AnalyzerSymbolHelpers.DoesNotBeginNestedFunction(ancestor))
            {
                // The DisposeAsync call runs when the enclosing delegate is invoked, not at its
                // textual position, so a StopAsync written outside the function says nothing about it.
                return false;
            }

            if (ancestor is BlockSyntax or SwitchSectionSyntax && HasStopAsyncBeforeInBlock(ancestor, variable, disposeAsyncCall, semanticModel))
            {
                return true;
            }

            if (ancestor is FinallyClauseSyntax finallyClause &&
                finallyClause.Parent is TryStatementSyntax tryStatement &&
                ContainsStopAsyncForVariable(tryStatement.Block, variable, semanticModel))
            {
                return true;
            }
        }

        // Fall back to checking at the member level (method, constructor, or top-level program).
        IEnumerable<StatementSyntax>? statements = AnalyzerSymbolHelpers.GetTopLevelStatements(node);
        return HasStopAsyncBeforeInStatements(statements, variable, disposeAsyncCall, semanticModel);
    }

    private static bool ContainsStopAsyncForVariable(SyntaxNode scope, ISymbol variable, SemanticModel semanticModel)
    {
        return scope.DescendantNodes(descendIntoChildren: AnalyzerSymbolHelpers.DoesNotBeginNestedFunction)
            .OfType<InvocationExpressionSyntax>()
            .Any(invocation => IsStopAsyncOn(invocation, variable, semanticModel));
    }

    private static bool HasStopAsyncBeforeInBlock(SyntaxNode block, ISymbol variable, InvocationExpressionSyntax disposeAsyncCall, SemanticModel semanticModel)
    {
        IEnumerable<StatementSyntax> statements = AnalyzerSymbolHelpers.GetStatements(block);

        return HasStopAsyncBeforeInStatements(statements, variable, disposeAsyncCall, semanticModel);
    }

    private static bool HasStopAsyncBeforeInStatements(
        IEnumerable<StatementSyntax> statements,
        ISymbol variable,
        InvocationExpressionSyntax disposeAsyncCall,
        SemanticModel semanticModel)
    {
        // Find the statement containing the DisposeAsync call
        StatementSyntax? disposeStatement = statements.FirstOrDefault(s => s.Contains(disposeAsyncCall));
        if (disposeStatement == null)
        {
            return false;
        }

        // Look for StopAsync calls on the same variable in all statements before DisposeAsync.
        return ContainsStopAsync(statements.TakeWhile(s => s != disposeStatement), variable, semanticModel);
    }

    /// <summary>
    /// A driver disposed implicitly by an <c>await using</c>, with the statements that run before the disposal.
    /// </summary>
    private sealed class AwaitUsingDriver
    {
        public AwaitUsingDriver(Location location, string variableName, ISymbol? variable, IEnumerable<StatementSyntax> scope)
        {
            this.Location = location;
            this.VariableName = variableName;
            this.Variable = variable;
            this.Scope = scope;
        }

        public Location Location { get; }

        public string VariableName { get; }

        public ISymbol? Variable { get; }

        public IEnumerable<StatementSyntax> Scope { get; }
    }
}
