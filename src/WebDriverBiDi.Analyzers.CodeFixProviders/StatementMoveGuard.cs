// <copyright file="StatementMoveGuard.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Decides whether statements can be moved past other statements of a method without changing whether they run or what
/// they find in state that names alone do not show: a field a called method sets, say.
/// </summary>
internal sealed class StatementMoveGuard
{
    private readonly SemanticModel semanticModel;

    // The locals that a lambda or a local function of the method changes, so that a call may change them.
    private readonly HashSet<string> localsChangedByNestedFunctions;

    /// <summary>
    /// Initializes a new instance of the <see cref="StatementMoveGuard"/> class.
    /// </summary>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="method">The method holding the statements.</param>
    /// <param name="driverVariableName">The name of the driver variable.</param>
    public StatementMoveGuard(SemanticModel semanticModel, MethodDeclarationSyntax method, string? driverVariableName)
    {
        this.semanticModel = semanticModel;
        List<SyntaxNode> nestedFunctions = method.DescendantNodes().Where(IsFunction).ToList();
        this.localsChangedByNestedFunctions = new(nestedFunctions.SelectMany(CodeFixHelpers.GetWrittenNames).Select(name => name.ValueText)
            .Concat(nestedFunctions.SelectMany(function => function.DescendantNodes())
                .OfType<IdentifierNameSyntax>()
                .Where(name => CodeFixHelpers.MayChangeObject(semanticModel, name, driverVariableName))
                .Select(name => name.Identifier.ValueText)));
    }

    /// <summary>
    /// Determines whether moving statements past others may change what the program does.
    /// </summary>
    /// <param name="movedStatements">The statements to move.</param>
    /// <param name="passedOverStatements">The statements, or the parts of one, that they are moved past.</param>
    /// <returns><see langword="true"/> if the move may change the program; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A statement that may leave the code early decides whether the moved ones run. A method of the project itself that
    /// uses members may read or change any of them, as may a delegate or the accessor of a property, so a member
    /// mentioned on one side cannot cross such a call on the other. The library and the framework do not know the
    /// project's members.
    /// </remarks>
    public bool ChangesProgram(IReadOnlyCollection<SyntaxNode> movedStatements, IReadOnlyCollection<SyntaxNode> passedOverStatements)
    {
        return passedOverStatements.Any(LeavesEarly)
            || (movedStatements.Any(this.MentionsSharedState) && passedOverStatements.Any(this.RunsProjectCode))
            || (movedStatements.Any(this.RunsProjectCode) && passedOverStatements.Any(this.MentionsSharedState));
    }

    private static bool IsFunction(SyntaxNode node) => node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax;

    // Code in a nested function runs only when the function is called.
    private static IEnumerable<SyntaxNode> GetExecutedNodes(SyntaxNode statement)
    {
        return IsFunction(statement) ? [] : statement.DescendantNodesAndSelf(node => !IsFunction(node));
    }

    // The rules do not report in code with a goto.
    private static bool LeavesEarly(SyntaxNode statement)
    {
        return GetExecutedNodes(statement).Any(node => node switch
        {
            ReturnStatementSyntax or ThrowStatementSyntax or ThrowExpressionSyntax or YieldStatementSyntax => true,
            BreakStatementSyntax => !node.Ancestors().TakeWhile(ancestor => ancestor != statement.Parent).Any(ancestor => IsLoop(ancestor) || ancestor is SwitchStatementSyntax),
            ContinueStatementSyntax => !node.Ancestors().TakeWhile(ancestor => ancestor != statement.Parent).Any(IsLoop),
            _ => false,
        });
    }

    private static HashSet<IMethodSymbol> NewMethodSet() => new(SymbolEqualityComparer.Default);

    private static bool IsLoop(SyntaxNode node) => node is WhileStatementSyntax or DoStatementSyntax or ForStatementSyntax or CommonForEachStatementSyntax;

    private bool RunsProjectCode(SyntaxNode statement) => this.RunsProjectCode(statement, NewMethodSet());

    private bool RunsProjectCode(SyntaxNode statement, HashSet<IMethodSymbol> followedMethods)
    {
        return GetExecutedNodes(statement).Any(node => (node is InvocationExpressionSyntax or IdentifierNameSyntax) && this.semanticModel.GetSymbolInfo(node).Symbol switch
        {
            IMethodSymbol method => node is InvocationExpressionSyntax && (method.MethodKind == MethodKind.DelegateInvoke || (this.IsDeclaredInProject(method) && this.UsesSharedState(method, followedMethods))),
            IPropertySymbol property => this.IsDeclaredInProject(property) && !property.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property)),
            _ => false,
        });
    }

    // A method whose body can be read here is known by it. An override may do anything, as may a method in another file.
    // One already followed adds nothing: had it used shared state, the search would have ended there.
    private bool UsesSharedState(IMethodSymbol method, HashSet<IMethodSymbol> followedMethods)
    {
        return followedMethods.Add(method.OriginalDefinition)
            && (method.IsVirtual || method.IsAbstract || method.IsOverride
                || method.DeclaringSyntaxReferences.Any(reference => reference.SyntaxTree != this.semanticModel.SyntaxTree
                    || reference.GetSyntax().ChildNodes().Any(node => this.MentionsSharedState(node, followedMethods))));
    }

    private bool IsDeclaredInProject(ISymbol symbol)
    {
        return SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, this.semanticModel.Compilation.Assembly);
    }

    private bool MentionsSharedState(SyntaxNode statement) => this.MentionsSharedState(statement, NewMethodSet());

    private bool MentionsSharedState(SyntaxNode statement, HashSet<IMethodSymbol> followedMethods)
    {
        return this.RunsProjectCode(statement, followedMethods) || GetExecutedNodes(statement).OfType<IdentifierNameSyntax>().Any(name => this.semanticModel.GetSymbolInfo(name).Symbol switch
        {
            // A member of an object held in a variable is the object's, which the caller judges by the variable.
            IFieldSymbol or IPropertySymbol => name.Parent is not MemberBindingExpressionSyntax
                && !(name.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == name && this.IsReachedThroughVariable(memberAccess)),
            IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } } => true,
            ILocalSymbol or IParameterSymbol => this.localsChangedByNestedFunctions.Contains(name.Identifier.ValueText),
            _ => false,
        });
    }

    private bool IsReachedThroughVariable(MemberAccessExpressionSyntax memberAccess)
    {
        return memberAccess.Expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(name => this.semanticModel.GetSymbolInfo(name).Symbol is ILocalSymbol or IParameterSymbol);
    }
}
