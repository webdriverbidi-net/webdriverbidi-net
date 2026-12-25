// <copyright file="LocalOwnership.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Decides, from the nodes of a local's scope, whether a disposable local is disposed there or handed to another
/// owner. Shared by the rules that report a local left undisposed.
/// </summary>
internal static class LocalOwnership
{
    /// <summary>
    /// Determines whether a local is disposed in its scope: by a disposal method called on it, or passed as a method
    /// group to code that takes over calling it, or by a classic <c>using (local)</c> statement.
    /// </summary>
    /// <param name="scopeNodes">The nodes of the local's scope.</param>
    /// <param name="variableName">The local's name.</param>
    /// <param name="disposalMethodNames">The methods that dispose it.</param>
    /// <returns><see langword="true"/> if the local is disposed; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// A disposal call counts through the receiver wrappers <c>local!</c>, <c>local?.</c>, parentheses and casts. A
    /// disposal delegate merely kept in a local disposes nothing.
    /// </remarks>
    internal static bool IsDisposed(IEnumerable<SyntaxNode> scopeNodes, string variableName, IReadOnlyCollection<string> disposalMethodNames)
    {
        return scopeNodes.Any(node => node switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Parent is InvocationExpressionSyntax or ArgumentSyntax
                && IsDisposalOf(memberAccess, memberAccess.Name, variableName, disposalMethodNames),
            MemberBindingExpressionSyntax memberBinding => IsDisposalOf(memberBinding, memberBinding.Name, variableName, disposalMethodNames),
            UsingStatementSyntax usingStatement => usingStatement.Expression is IdentifierNameSyntax identifier && identifier.Identifier.ValueText == variableName,
            _ => false,
        });
    }

    /// <summary>
    /// Determines whether a local is handed to something else in its scope, so that disposing it is no longer this
    /// scope's business.
    /// </summary>
    /// <param name="scopeNodes">The nodes of the local's scope.</param>
    /// <param name="variableName">The local's name.</param>
    /// <param name="isOwnershipTransfer">Determines whether passing the local as an argument hands it over.</param>
    /// <returns><see langword="true"/> if the local is returned, stored, passed, or placed in a collection; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// The mention may be wrapped (<c>return (local);</c>, <c>return local!;</c>, a cast, one arm of a conditional, or
    /// an operand of <c>as</c> or <c>??</c>) before it reaches the construct that hands it over, so the wrappers are
    /// peeled first. A local given another name is handed on: whatever happens to it happens under that name. A
    /// mention that merely uses the local has a parent outside the list below.
    /// </remarks>
    internal static bool IsHandedOff(IEnumerable<SyntaxNode> scopeNodes, string variableName, Func<ArgumentSyntax, bool> isOwnershipTransfer)
    {
        return scopeNodes.OfType<IdentifierNameSyntax>().Any(identifier =>
            identifier.Identifier.ValueText == variableName && IsHandOffPosition(identifier, isOwnershipTransfer));
    }

    /// <summary>
    /// Determines whether the local's <c>ConfigureAwait</c> result is an <c>await using</c> resource, the form CA2007
    /// asks library code to write: <c>await using (local.ConfigureAwait(false))</c> or
    /// <c>await using ConfiguredAsyncDisposable resource = local.ConfigureAwait(false);</c>.
    /// </summary>
    /// <param name="scopeNodes">The nodes of the local's scope.</param>
    /// <param name="variableName">The local's name.</param>
    /// <returns><see langword="true"/> if the local is disposed that way; otherwise <see langword="false"/>.</returns>
    internal static bool IsDisposedThroughConfigureAwait(IEnumerable<SyntaxNode> scopeNodes, string variableName)
    {
        return scopeNodes.OfType<InvocationExpressionSyntax>().Any(invocation =>
            AnalyzerSymbolHelpers.GetInvokedName(invocation)?.Identifier.ValueText == "ConfigureAwait"
            && AnalyzerSymbolHelpers.GetMemberChainRoot(invocation.Expression, out int memberDepth)?.Identifier.ValueText == variableName
            && memberDepth == 1
            && AnalyzerSymbolHelpers.PeelExpressionWrappers(invocation).Parent switch
            {
                UsingStatementSyntax => true,
                EqualsValueClauseSyntax { Parent.Parent.Parent: LocalDeclarationStatementSyntax resourceDeclaration } => resourceDeclaration.UsingKeyword.IsKind(SyntaxKind.UsingKeyword),
                EqualsValueClauseSyntax { Parent.Parent.Parent: UsingStatementSyntax } => true,
                _ => false,
            });
    }

    /// <summary>
    /// Determines whether the local receives a method neither the library nor the framework declares: a derived
    /// type's own method, or a consumer's extension method, either of which may dispose it.
    /// </summary>
    /// <param name="scopeNodes">The nodes of the local's scope.</param>
    /// <param name="variableName">The local's name.</param>
    /// <param name="semanticModel">The semantic model.</param>
    /// <returns><see langword="true"/> if such a method is called on the local; otherwise <see langword="false"/>.</returns>
    internal static bool IsReceiverOfNonLibraryMethod(IEnumerable<SyntaxNode> scopeNodes, string variableName, SemanticModel semanticModel)
    {
        return scopeNodes.OfType<InvocationExpressionSyntax>().Any(invocation =>
            AnalyzerSymbolHelpers.GetMemberChainRoot(invocation.Expression, out int memberDepth)?.Identifier.ValueText == variableName
            && memberDepth == 1
            && semanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol method
            && !AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(method.ContainingType)
            && !IsInSystemNamespace(method.ContainingType));
    }

    private static bool IsHandOffPosition(IdentifierNameSyntax identifier, Func<ArgumentSyntax, bool> isOwnershipTransfer)
    {
        // local as IDisposable and other ?? local are the same object under another type or name.
        SyntaxNode mention = AnalyzerSymbolHelpers.PeelExpressionWrappers(identifier);
        bool isRetyped = false;
        while (mention.Parent is BinaryExpressionSyntax binary && (binary.IsKind(SyntaxKind.AsExpression) || binary.IsKind(SyntaxKind.CoalesceExpression)))
        {
            mention = AnalyzerSymbolHelpers.PeelExpressionWrappers(binary);
            isRetyped = true;
        }

        return mention.Parent switch
        {
            // What is called through the other type is not followed: (local as IDisposable)?.Dispose().
            MemberAccessExpressionSyntax or ConditionalAccessExpressionSyntax => isRetyped,

            // Given another name by a pattern: local is IDisposable disposable.
            IsPatternExpressionSyntax patternMatch => patternMatch.Pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Any(),
            ReturnStatementSyntax or YieldStatementSyntax => true,
            AssignmentExpressionSyntax assignment => assignment.Right == mention,
            ArgumentSyntax argument => isOwnershipTransfer(argument),
            ExpressionElementSyntax or InitializerExpressionSyntax or EqualsValueClauseSyntax => true,

            // Returned by a lambda: () => local.
            AnonymousFunctionExpressionSyntax function => function.ExpressionBody == mention,

            // Returned by an expression-bodied local function, or placed in an anonymous object: new { local }.
            ArrowExpressionClauseSyntax or AnonymousObjectMemberDeclaratorSyntax => true,
            _ => false,
        };
    }

    private static bool IsDisposalOf(ExpressionSyntax member, SimpleNameSyntax methodName, string variableName, IReadOnlyCollection<string> disposalMethodNames)
    {
        return disposalMethodNames.Contains(methodName.Identifier.ValueText)
            && AnalyzerSymbolHelpers.GetMemberChainRoot(member, out int memberDepth) is { } receiver
            && memberDepth == 1
            && receiver.Identifier.ValueText == variableName;
    }

    private static bool IsInSystemNamespace(INamedTypeSymbol type)
    {
        INamespaceSymbol current = type.ContainingNamespace;
        while (current.ContainingNamespace is { IsGlobalNamespace: false } outer)
        {
            current = outer;
        }

        return current.Name == "System";
    }
}
