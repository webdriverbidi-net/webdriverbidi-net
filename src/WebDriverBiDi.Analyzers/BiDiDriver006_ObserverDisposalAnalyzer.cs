// <copyright file="BiDiDriver006_ObserverDisposalAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects EventObserver instances created without proper disposal.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver006_ObserverDisposalAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI006";

    private const string Category = "Usage";

    private static readonly LocalizableString Title = "Event subscription handle should be disposed";

    private static readonly LocalizableString MessageFormat = "{0} '{1}' is not disposed. Consider using a 'using' statement or calling Dispose() when done.";

    private static readonly LocalizableString Description = "The handle returned by AddObserver, AddDataCollector, or Subscribe on a ToObservable() sequence keeps the subscription alive, and a handle that is never disposed keeps receiving and queueing events, which is a memory leak. Use a 'using' statement or explicitly dispose the handle when it is no longer needed; an observer also accepts Unobserve().";

    private static readonly string[] HandleDisposalMethodNames = ["Unobserve", "Dispose", "DisposeAsync"];

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi006");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeMethodDeclaration, AnalyzerSymbolHelpers.ExecutableBodyKinds);
    }

    private static void AnalyzeMethodDeclaration(SyntaxNodeAnalysisContext context)
    {
        // Find all local variable declarations that store an event subscription handle. Each local is keyed by its
        // declarator rather than its name: two sibling scopes may each declare a local of the same name, and each is a
        // separate handle that must be judged on its own.
        Dictionary<VariableDeclaratorSyntax, string> observerVariables = [];

        foreach (VariableDeclaratorSyntax variable in AnalyzerSymbolHelpers.GetBodyDescendantNodes(context.Node).OfType<VariableDeclaratorSyntax>())
        {
            // A declarator always belongs to a variable declaration; only one made by a local declaration statement is a
            // handle this rule tracks, as opposed to the resource of a using, for or fixed statement.
            if (variable.Parent!.Parent is LocalDeclarationStatementSyntax
                && variable.Initializer is not null
                && AnalyzerSymbolHelpers.Unwrap(variable.Initializer.Value) is InvocationExpressionSyntax invocation
                && AnalyzerSymbolHelpers.GetEventSubscriptionHandle(context.SemanticModel, invocation) is { } handle)
            {
                observerVariables[variable] = handle.HandleTypeName;
            }
        }

        // A handle assigned after its declaration leaks exactly as one assigned in it, so the
        // declaration is tracked from the assignment too. The declaration is still what the fix and the
        // report anchor to, so the assignment is matched back to the local it assigns.
        IEnumerable<AssignmentExpressionSyntax> assignments = AnalyzerSymbolHelpers.GetBodyDescendantNodes(context.Node)
            .OfType<AssignmentExpressionSyntax>()
            .Where(assignment => assignment.IsKind(SyntaxKind.SimpleAssignmentExpression));

        foreach (AssignmentExpressionSyntax assignment in assignments)
        {
            // An assignment that is itself the resource of a using statement -- `using (observer =
            // event.AddObserver(...))` -- is disposed by that statement, and the bare declaration it
            // writes to carries no using keyword for IsInUsingStatement to find.
            if (AnalyzerSymbolHelpers.Unwrap(assignment.Left) is not IdentifierNameSyntax assignedName
                || LocalOwnership.IsUsingResource(assignment)
                || AnalyzerSymbolHelpers.IsHandedToOtherCode(assignment)
                || AnalyzerSymbolHelpers.Unwrap(assignment.Right) is not InvocationExpressionSyntax assignedInvocation
                || AnalyzerSymbolHelpers.GetEventSubscriptionHandle(context.SemanticModel, assignedInvocation) is not { } assignedHandle
                || context.SemanticModel.GetSymbolInfo(assignedName).Symbol is not ILocalSymbol assignedLocal
                || assignedLocal.DeclaringSyntaxReferences[0].GetSyntax() is not VariableDeclaratorSyntax { Parent.Parent: LocalDeclarationStatementSyntax } assignedDeclarator)
            {
                continue;
            }

            if (!observerVariables.ContainsKey(assignedDeclarator))
            {
                observerVariables[assignedDeclarator] = assignedHandle.HandleTypeName;
            }
        }

        // Check if the handles are disposed
        foreach (KeyValuePair<VariableDeclaratorSyntax, string> observerVariable in observerVariables)
        {
            VariableDeclaratorSyntax variable = observerVariable.Key;

            // The declarator was admitted above only as part of a local declaration statement.
            LocalDeclarationStatementSyntax declaration = (LocalDeclarationStatementSyntax)variable.Parent!.Parent!;

            // Check if it's in a using statement
            if (IsInUsingStatement(declaration))
            {
                continue;
            }

            // Skip when the observer is disposed, released by id, returned, or stored elsewhere. Only the local's own
            // scope is searched, which is everywhere this local can be mentioned.
            string variableName = variable.Identifier.ValueText;
            if (IsObserverHandled(AnalyzerSymbolHelpers.GetLocalScopeDescendantNodes(variable), variableName, context.SemanticModel))
            {
                continue;
            }

            // Report diagnostic on just the variable identifier
            Location location = variable.Identifier.GetLocation();
            Diagnostic diagnostic = Diagnostic.Create(Rule, location, observerVariable.Value, variableName);
            context.ReportDiagnostic(diagnostic);
        }
    }

    private static bool IsInUsingStatement(LocalDeclarationStatementSyntax declaration)
    {
        // Check if this is a using declaration (C# 8.0+)
        if (declaration.UsingKeyword.IsKind(SyntaxKind.UsingKeyword))
        {
            return true;
        }

        return false;
    }

    private static bool IsObserverHandled(IEnumerable<SyntaxNode> scopeNodes, string variableName, SemanticModel semanticModel)
    {
        // The observer is not leaked when it is disposed, handed to another owner (returned, stored, or passed on), or
        // when its Id is: ObservableEvent.RemoveObserver(observer.Id) releases it, and an Id kept elsewhere can.
        return LocalOwnership.IsDisposed(scopeNodes, variableName, HandleDisposalMethodNames)
            || LocalOwnership.IsDisposedThroughConfigureAwait(scopeNodes, variableName)
            || LocalOwnership.IsHandedOff(scopeNodes, variableName, argument => true)
            || LocalOwnership.IsReceiverOfNonLibraryMember(scopeNodes, variableName, semanticModel)
            || IsIdHandedOn(scopeNodes, variableName);
    }

    private static bool IsIdHandedOn(IEnumerable<SyntaxNode> scopeNodes, string variableName)
    {
        return scopeNodes.Any(node => node switch
        {
            MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Id" } memberAccess => IsReadFrom(memberAccess, variableName)
                && AnalyzerSymbolHelpers.IsHandedToOtherCode(memberAccess),

            // observer?.Id, whose value is that of the conditional access around it.
            MemberBindingExpressionSyntax { Name.Identifier.ValueText: "Id", Parent: ConditionalAccessExpressionSyntax conditionalAccess } memberBinding => IsReadFrom(memberBinding, variableName)
                && AnalyzerSymbolHelpers.IsHandedToOtherCode(conditionalAccess),
            _ => false,
        });
    }

    private static bool IsReadFrom(ExpressionSyntax member, string variableName)
    {
        return AnalyzerSymbolHelpers.GetMemberChainRoot(member, out int memberDepth)?.Identifier.ValueText == variableName && memberDepth == 1;
    }
}
