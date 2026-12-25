// <copyright file="LocalOwnership.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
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
    /// The mention may be wrapped (<c>return (local);</c>, <c>return local!;</c>, a cast, or one arm of a conditional)
    /// before it reaches the construct that hands it over, so the wrappers are peeled first. A mention that merely uses
    /// the local has a parent outside the list below.
    /// </remarks>
    internal static bool IsHandedOff(IEnumerable<SyntaxNode> scopeNodes, string variableName, Func<ArgumentSyntax, bool> isOwnershipTransfer)
    {
        return scopeNodes.OfType<IdentifierNameSyntax>().Any(identifier =>
            identifier.Identifier.ValueText == variableName && IsHandOffPosition(identifier, isOwnershipTransfer));
    }

    private static bool IsHandOffPosition(IdentifierNameSyntax identifier, Func<ArgumentSyntax, bool> isOwnershipTransfer)
    {
        SyntaxNode mention = AnalyzerSymbolHelpers.PeelExpressionWrappers(identifier);
        return mention.Parent switch
        {
            ReturnStatementSyntax or YieldStatementSyntax => true,
            AssignmentExpressionSyntax assignment => assignment.Right == mention,
            ArgumentSyntax argument => isOwnershipTransfer(argument),
            ExpressionElementSyntax or InitializerExpressionSyntax or EqualsValueClauseSyntax => true,

            // Returned by a lambda: () => local.
            AnonymousFunctionExpressionSyntax function => function.ExpressionBody == mention,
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
}
