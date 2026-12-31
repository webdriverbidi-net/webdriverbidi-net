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
    /// Determines whether a local is disposed in its scope: by a disposal method called on it, or handed as a method
    /// group to code that takes over calling it (passed, returned, stored in a field, subscribed to an event), or by a
    /// classic <c>using (local)</c> statement, whose resource may be <c>local as IDisposable</c>.
    /// </summary>
    /// <param name="scopeNodes">The nodes of the local's scope.</param>
    /// <param name="variableName">The local's name.</param>
    /// <param name="disposalMethodNames">The methods that dispose it.</param>
    /// <returns><see langword="true"/> if the local is disposed; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// A disposal call counts through the receiver wrappers <c>local!</c>, <c>local?.</c>, parentheses and casts. A
    /// disposal delegate kept in a local disposes nothing until that local is used.
    /// </remarks>
    internal static bool IsDisposed(IEnumerable<SyntaxNode> scopeNodes, string variableName, IReadOnlyCollection<string> disposalMethodNames)
    {
        return scopeNodes.Any(node => node switch
        {
            MemberAccessExpressionSyntax memberAccess => IsDisposalOf(memberAccess, memberAccess.Name, variableName, disposalMethodNames)
                && (memberAccess.Parent is InvocationExpressionSyntax || IsMethodGroupHandedOn(memberAccess, scopeNodes)),
            MemberBindingExpressionSyntax memberBinding => IsDisposalOf(memberBinding, memberBinding.Name, variableName, disposalMethodNames),
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText == variableName && AnalyzerSymbolHelpers.PeelValueWrappers(identifier, out _).Parent is UsingStatementSyntax,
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
    /// The mention may be wrapped (<c>return (local);</c>, <c>return local!;</c>, a cast, one arm of a conditional or a
    /// <c>switch</c> expression, a tuple, or an operand of <c>as</c> or <c>??</c>) before it reaches the construct that hands it over, so the wrappers are
    /// peeled first. A local given another name is handed on: whatever happens to it happens under that name. A
    /// mention that merely uses the local has a parent outside the list below.
    /// </remarks>
    internal static bool IsHandedOff(IEnumerable<SyntaxNode> scopeNodes, string variableName, Func<ArgumentSyntax, bool> isOwnershipTransfer)
    {
        return scopeNodes.OfType<IdentifierNameSyntax>().Any(identifier =>
            identifier.Identifier.ValueText == variableName && AnalyzerSymbolHelpers.IsHandedToOtherCode(identifier, isOwnershipTransfer));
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
            && IsUsingHeader(AnalyzerSymbolHelpers.PeelExpressionWrappers(invocation).Parent));
    }

    /// <summary>
    /// Determines whether the local is used through a member neither the library nor the framework declares, which may
    /// dispose it: a derived type's own method or task-returning property, or a consumer's extension method or property.
    /// </summary>
    /// <param name="scopeNodes">The nodes of the local's scope.</param>
    /// <param name="variableName">The local's name.</param>
    /// <param name="semanticModel">The semantic model.</param>
    /// <returns><see langword="true"/> if such a member of the local is used; otherwise <see langword="false"/>.</returns>
    internal static bool IsReceiverOfNonLibraryMember(IEnumerable<SyntaxNode> scopeNodes, string variableName, SemanticModel semanticModel)
    {
        return scopeNodes.Where(node => node is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax).Any(member =>
            AnalyzerSymbolHelpers.GetMemberChainRoot((ExpressionSyntax)member, out int memberDepth)?.Identifier.ValueText == variableName
            && memberDepth == 1
            && IsUnknownToLibrary(member, semanticModel));
    }

    /// <summary>
    /// Determines whether a member access calls a method, or reads a property, that neither the library nor the framework
    /// declares and that may do anything to its receiver.
    /// </summary>
    /// <param name="member">The member access, or the member bound through a null-conditional access.</param>
    /// <param name="semanticModel">The semantic model.</param>
    /// <returns><see langword="true"/> if what the member does is not known; otherwise <see langword="false"/>.</returns>
    internal static bool IsUnknownToLibrary(SyntaxNode member, SemanticModel semanticModel)
    {
        ISymbol? symbol = semanticModel.GetSymbolInfo(member).Symbol;
        return symbol is IMethodSymbol method
            ? member.Parent is InvocationExpressionSyntax
                && !AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(method.ContainingType)
                && !IsInSystemNamespace(method.ContainingType)
            : DriverStartStateWalker.RunsCodeUnknownToLibrary(symbol);
    }

    /// <summary>
    /// Determines whether a value assigned to a local is disposed by the <c>using</c> it is written in:
    /// <c>using (local = Create())</c>, <c>await using ((local = Create()).ConfigureAwait(false))</c>.
    /// </summary>
    /// <param name="assignment">The assignment.</param>
    /// <returns><see langword="true"/> if the assigned value is the resource of a <c>using</c>; otherwise <see langword="false"/>.</returns>
    internal static bool IsUsingResource(AssignmentExpressionSyntax assignment)
    {
        SyntaxNode resource = AnalyzerSymbolHelpers.PeelExpressionWrappers(assignment);
        return IsUsingHeader(resource.Parent)
            || (resource.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait", Parent: InvocationExpressionSyntax configured }
                && IsUsingHeader(AnalyzerSymbolHelpers.PeelExpressionWrappers(configured).Parent));
    }

    private static bool IsUsingHeader(SyntaxNode? node)
    {
        return node switch
        {
            UsingStatementSyntax => true,
            EqualsValueClauseSyntax { Parent.Parent.Parent: LocalDeclarationStatementSyntax resourceDeclaration } => resourceDeclaration.UsingKeyword.IsKind(SyntaxKind.UsingKeyword),
            EqualsValueClauseSyntax { Parent.Parent.Parent: UsingStatementSyntax } => true,
            _ => false,
        };
    }

    /// <summary>
    /// Determines whether a disposal method taken as a method group reaches code that may call it. One kept in a local
    /// does when that local is mentioned again, other than to give it another value.
    /// </summary>
    private static bool IsMethodGroupHandedOn(MemberAccessExpressionSyntax methodGroup, IEnumerable<SyntaxNode> scopeNodes)
    {
        return AnalyzerSymbolHelpers.PeelValueWrappers(methodGroup, out _).Parent switch
        {
            EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax holder } => IsUsed(holder.Identifier.ValueText, scopeNodes),
            AssignmentExpressionSyntax assignment when AnalyzerSymbolHelpers.Unwrap(assignment.Left) is IdentifierNameSyntax target => IsUsed(target.Identifier.ValueText, scopeNodes)
                || !scopeNodes.OfType<VariableDeclaratorSyntax>().Any(local => local.Identifier.ValueText == target.Identifier.ValueText),
            _ => AnalyzerSymbolHelpers.IsHandedToOtherCode(methodGroup),
        };
    }

    private static bool IsUsed(string variableName, IEnumerable<SyntaxNode> scopeNodes)
    {
        return scopeNodes.OfType<IdentifierNameSyntax>().Any(identifier =>
            identifier.Identifier.ValueText == variableName
            && !AnalyzerSymbolHelpers.IsAssignedTo(identifier));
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
