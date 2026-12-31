// <copyright file="BiDiDriver041_UndisposedDriverResourceAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects a <c>BiDiDriver</c>, <c>Transport</c> or <c>Connection</c> created into a local and never
/// disposed.
/// </summary>
/// <remarks>
/// All three hold a connection to the remote end and the task reading from it, and implement only
/// <see cref="System.IAsyncDisposable"/>, which the .NET analyzers for undisposed objects (CA2000) do not consider.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver041_UndisposedDriverResourceAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI041";

    private const string Category = "Reliability";

    private static readonly string[] ResourceTypeNames = ["BiDiDriver", "Transport", "Connection"];

    private static readonly string[] DisposalMethodNames = ["DisposeAsync"];

    private static readonly LocalizableString Title = "Driver, transport or connection not disposed";

    private static readonly LocalizableString MessageFormat = "{0} '{1}' is created here and never disposed. Declare it with 'await using', call DisposeAsync() when done, or hand it to an owner that disposes it.";

    private static readonly LocalizableString Description = "A BiDiDriver, Transport or Connection holds a connection to the remote end and the task that reads from it, and releases them only when disposed. One created into a local that is never disposed, returned, stored or passed on leaks them.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi041");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeLocalDeclaration, SyntaxKind.LocalDeclarationStatement);
        context.RegisterSyntaxNodeAction(AnalyzeAssignment, SyntaxKind.SimpleAssignmentExpression);
    }

    private static void AnalyzeAssignment(SyntaxNodeAnalysisContext context)
    {
        // A local given its instance after its declaration: BiDiDriver driver; driver = new BiDiDriver(...);
        AssignmentExpressionSyntax assignment = (AssignmentExpressionSyntax)context.Node;
        if (AnalyzerSymbolHelpers.Unwrap(assignment.Left) is IdentifierNameSyntax target
            && AnalyzerSymbolHelpers.Unwrap(assignment.Right) is BaseObjectCreationExpressionSyntax creation
            && !LocalOwnership.IsUsingResource(assignment)
            && !AnalyzerSymbolHelpers.IsHandedToOtherCode(assignment, argument => IsOwnershipTransfer(argument, context.SemanticModel))
            && context.SemanticModel.GetSymbolInfo(target).Symbol is ILocalSymbol local
            && local.DeclaringSyntaxReferences[0].GetSyntax() is VariableDeclaratorSyntax variable)
        {
            ReportIfNeverDisposed(context, variable, creation, target.GetLocation());
        }
    }

    private static void AnalyzeLocalDeclaration(SyntaxNodeAnalysisContext context)
    {
        LocalDeclarationStatementSyntax declaration = (LocalDeclarationStatementSyntax)context.Node;

        // A using or await using declaration disposes the local at the end of its scope.
        if (declaration.UsingKeyword.IsKind(SyntaxKind.UsingKeyword))
        {
            return;
        }

        foreach (VariableDeclaratorSyntax variable in declaration.Declaration.Variables)
        {
            // Only an instance this method creates is its to dispose; one from a factory or a parameter may be owned
            // elsewhere.
            if (variable.Initializer is not null && AnalyzerSymbolHelpers.Unwrap(variable.Initializer.Value) is BaseObjectCreationExpressionSyntax creation)
            {
                ReportIfNeverDisposed(context, variable, creation, variable.Identifier.GetLocation());
            }
        }
    }

    private static void ReportIfNeverDisposed(SyntaxNodeAnalysisContext context, VariableDeclaratorSyntax variable, BaseObjectCreationExpressionSyntax creation, Location location)
    {
        if (GetResourceTypeName(context.SemanticModel.GetTypeInfo(creation).Type) is not { } resourceTypeName)
        {
            return;
        }

        string variableName = variable.Identifier.ValueText;
        SyntaxNode[] scopeNodes = AnalyzerSymbolHelpers.GetLocalScopeDescendantNodes(variable).ToArray();
        if (LocalOwnership.IsDisposed(scopeNodes, variableName, DisposalMethodNames)
            || LocalOwnership.IsDisposedThroughConfigureAwait(scopeNodes, variableName)
            || LocalOwnership.IsHandedOff(scopeNodes, variableName, argument => IsOwnershipTransfer(argument, context.SemanticModel))
            || LocalOwnership.IsReceiverOfNonLibraryMember(scopeNodes, variableName, context.SemanticModel))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, location, resourceTypeName, variableName));
    }

    private static bool IsOwnershipTransfer(ArgumentSyntax argument, SemanticModel semanticModel)
    {
        // A module keeps the driver it is constructed with, but never disposes it.
        return !AnalyzerSymbolHelpers.IsModuleConstructionArgument(argument, semanticModel);
    }

    /// <summary>
    /// Gets the name of the library type a created type is or derives from, which the message names.
    /// </summary>
    /// <param name="type">The created type.</param>
    /// <returns><c>BiDiDriver</c>, <c>Transport</c> or <c>Connection</c>; or <see langword="null"/> for any other type.</returns>
    private static string? GetResourceTypeName(ITypeSymbol? type)
    {
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            string? match = ResourceTypeNames.FirstOrDefault(name => AnalyzerSymbolHelpers.IsLibraryTypeNamed(current, name));
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }
}
