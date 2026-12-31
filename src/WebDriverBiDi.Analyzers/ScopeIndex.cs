// <copyright file="ScopeIndex.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// The mentions of each variable in a scope, by name. A rule that asks about every variable of a long method reads the
/// method once through this, rather than once for each variable.
/// </summary>
/// <remarks>
/// An index holds nothing but what the syntax says, which never changes, so it is kept for as long as the syntax is and
/// shared by the rules that ask about it.
/// </remarks>
internal sealed class ScopeIndex
{
    private static readonly ConditionalWeakTable<object, ScopeIndex> Indexes = new();

    private readonly Lazy<ILookup<string, IdentifierNameSyntax>> mentions;
    private readonly Lazy<ILookup<string?, ExpressionSyntax>> members;
    private readonly Lazy<ILookup<string?, ExpressionSyntax>> rebindings;
    private readonly Lazy<HashSet<string>> declaredNames;

    private ScopeIndex(IEnumerable<SyntaxNode> nodes)
    {
        this.mentions = new(() => nodes.OfType<IdentifierNameSyntax>().ToLookup(identifier => identifier.Identifier.ValueText));
        this.members = new(() => nodes.Where(node => node is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax).Cast<ExpressionSyntax>().ToLookup(GetReceiverName));
        this.rebindings = new(() => nodes.SelectMany(GetReboundTargets).ToLookup(GetVariableName));
        this.declaredNames = new(() => new HashSet<string>(nodes.OfType<VariableDeclaratorSyntax>().Select(declarator => declarator.Identifier.ValueText)));
    }

    /// <summary>
    /// Gets the index of a member's body or of a block. For a compilation unit, it covers the top-level statements.
    /// </summary>
    /// <param name="scope">The member, the compilation unit or the block.</param>
    /// <returns>The index.</returns>
    internal static ScopeIndex Of(SyntaxNode scope)
    {
        return Indexes.GetValue(scope, _ => new ScopeIndex(scope is MemberDeclarationSyntax or CompilationUnitSyntax ? AnalyzerSymbolHelpers.GetBodyDescendantNodes(scope) : scope.DescendantNodes()));
    }

    /// <summary>
    /// Gets the index of a whole file.
    /// </summary>
    /// <param name="tree">The file's syntax tree.</param>
    /// <returns>The index.</returns>
    internal static ScopeIndex Of(SyntaxTree tree)
    {
        return Indexes.GetValue(tree, _ => new ScopeIndex(tree.GetRoot().DescendantNodes()));
    }

    /// <summary>
    /// Gets the identifiers with the given name, in source order.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The identifiers.</returns>
    internal IEnumerable<IdentifierNameSyntax> GetMentions(string name)
    {
        return this.mentions.Value[name];
    }

    /// <summary>
    /// Gets the members read directly from the variable with the given name, through any wrapper around it:
    /// <c>driver.Session</c>, <c>driver?.Session</c>, <c>driver!.Session</c>.
    /// </summary>
    /// <param name="name">The variable's name.</param>
    /// <returns>The member accesses and member bindings, in source order.</returns>
    internal IEnumerable<ExpressionSyntax> GetMembersOf(string name)
    {
        return this.members.Value[name];
    }

    /// <summary>
    /// Determines whether the scope declares a variable with the given name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> if it does; otherwise <see langword="false"/>.</returns>
    internal bool Declares(string name)
    {
        return this.declaredNames.Value.Contains(name);
    }

    /// <summary>
    /// Determines whether the scope may give a variable another value: by an assignment or a deconstruction to it, or
    /// through a reference taken to it (<c>Replace(ref driver)</c>, <c>ref BiDiDriver alias = ref driver</c>).
    /// </summary>
    /// <param name="variable">The variable.</param>
    /// <param name="semanticModel">The semantic model for the scope.</param>
    /// <returns><see langword="true"/> if the variable may be rebound; otherwise <see langword="false"/>.</returns>
    internal bool MayRebind(ISymbol variable, SemanticModel semanticModel)
    {
        return this.GetRebindings(variable, semanticModel).Any();
    }

    /// <summary>
    /// Gets the expressions naming a variable where it may be given another value.
    /// </summary>
    /// <param name="variable">The variable.</param>
    /// <param name="semanticModel">The semantic model for the scope.</param>
    /// <returns>The expressions, in source order.</returns>
    internal IEnumerable<ExpressionSyntax> GetRebindings(ISymbol variable, SemanticModel semanticModel)
    {
        return this.rebindings.Value[variable.Name].Where(target => SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(target).Symbol, variable));
    }

    private static string? GetReceiverName(ExpressionSyntax member)
    {
        IdentifierNameSyntax? root = AnalyzerSymbolHelpers.GetMemberChainRoot(member, out int memberDepth);
        return memberDepth == 1 ? root?.Identifier.ValueText : null;
    }

    private static IEnumerable<ExpressionSyntax> GetReboundTargets(SyntaxNode node)
    {
        IEnumerable<ExpressionSyntax> targets = node switch
        {
            AssignmentExpressionSyntax assignment => AnalyzerSymbolHelpers.GetAssignedTargets(assignment.Left),
            ArgumentSyntax argument when !argument.RefKindKeyword.IsKind(SyntaxKind.None) => [argument.Expression],
            RefExpressionSyntax reference => [reference.Expression],
            _ => [],
        };
        return targets.Select(AnalyzerSymbolHelpers.Unwrap);
    }

    private static string? GetVariableName(ExpressionSyntax target)
    {
        return target switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
            _ => null,
        };
    }
}
