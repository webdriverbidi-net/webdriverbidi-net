// <copyright file="BiDiDriver017_NullableListAddAnalyzer.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Analyzer that suggests using the null-coalescing assignment operator (??=) when adding
/// to nullable list properties, to avoid NullReferenceException when the property is null.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver017_NullableListAddAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI017";

    /// <summary>
    /// The key of the diagnostic property that carries the fully qualified name of the list's element
    /// type, for the code fix to insert.
    /// </summary>
    public const string ElementTypeFullNamePropertyName = "ElementTypeFullName";

    private const string Category = "Usage";

    private static readonly LocalizableString Title = "Use ??= when adding to nullable list property";

    private static readonly LocalizableString MessageFormat = "Use '??= new List<{0}>()' before adding to nullable list property '{1}' to avoid NullReferenceException when the property is null";

    private static readonly LocalizableString Description = "Use the null-coalescing assignment operator (??=) to initialize nullable list properties before adding items.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi017");

    private static readonly HashSet<string> AddMethodNames = new(StringComparer.Ordinal)
    {
        "Add",
        "AddRange",
        "Insert",
        "InsertRange",
    };

    // Minimally-qualified display names of the collection types whose nullable form this rule
    // flags. Both the short and namespace-qualified spellings are accepted so the lookup is
    // independent of how the symbol display format renders the type.
    // Compared against INamedTypeSymbol.Name, which carries no type arguments and no namespace, so
    // that matching costs no formatted display string.
    private static readonly HashSet<string> CollectionTypeNames = new(StringComparer.Ordinal)
    {
        "List",
        "IList",
        "ICollection",
    };

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        InvocationExpressionSyntax invocation = (InvocationExpressionSyntax)context.Node;
        SemanticModel semanticModel = context.SemanticModel;

        // Must be a method call like expr.Add(...) or expr.AddRange(...)
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
        {
            return;
        }

        if (!AddMethodNames.Contains(memberAccess.Name.Identifier.ValueText))
        {
            return;
        }

        // The fix emits ??=, which is C# 8. Reporting below that would offer a fix that does not
        // compile; until this rule read the declared type, the missing annotations hid the case. The
        // tree is one this C# analyzer was handed, so its options are always CSharpParseOptions.
        if (((CSharpParseOptions)memberAccess.SyntaxTree.Options).LanguageVersion < LanguageVersion.CSharp8)
        {
            return;
        }

        // Only flag when the receiver is a property access (not a local variable that we can't easily fix)
        // We need the property to be on a type - memberAccess.Expression could be IdentifierName (local)
        // or another MemberAccess. For params.BrowsingContextIds.Add(), the receiver is params.BrowsingContextIds - the
        // expression is params (IdentifierName) and the member is BrowsingContextIds. So memberAccess is
        // the full "params.BrowsingContextIds" - the expression part is "params". We need to verify the member
        // (BrowsingContextIds) is a property. GetSymbolInfo on memberAccess gives us the property symbol.
        ISymbol? receiverSymbol = semanticModel.GetSymbolInfo(memberAccess.Expression).Symbol;
        if (receiverSymbol is not IPropertySymbol propertySymbol)
        {
            return;
        }

        // The property's own declared type decides this, not the type of the expression here: the
        // expression's annotation comes from the calling code's nullable context, which is off in a
        // nullable-oblivious project -- the one place the compiler warns about none of this itself.
        // The declaration's annotation is read from the library's metadata either way.
        if (GetNullableListElementType(propertySymbol.Type) is not { } elementType)
        {
            return;
        }

        // The suggested fix assigns the property (Items ??= new List<T>()), so only a property the calling
        // code can assign is reported. A get-only property, such as the read-only list views on received
        // types (BrowsingContextInfo.Children), and one whose setter is init-only or not accessible here,
        // cannot take that assignment, and suggesting it would offer a fix that does not compile.
        if (propertySymbol.SetMethod is not { IsInitOnly: false } setter
            || !semanticModel.IsAccessible(memberAccess.Expression.SpanStart, setter))
        {
            return;
        }

        // Require the property's containing type to be a WebDriverBiDi type so an unrelated user
        // type with a nullable list property is not flagged with this BiDi-branded warning.
        if (!AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(propertySymbol.ContainingType))
        {
            return;
        }

        // The list is already known to exist when the compiler's flow analysis proves it, or, where nullable analysis
        // is off and gives no flow state, when an earlier statement of an enclosing block assigns it a list, an earlier
        // declaration's object initializer does, or a null test guards the call or leaves before it.
        // With nullable analysis on, a null-forgiving operator (parameters.Headers!) makes that state NotNull: the author
        // says that the list exists.
        ExpressionSyntax receiver = AnalyzerSymbolHelpers.Unwrap(memberAccess.Expression);
        NullableFlowState flowState = semanticModel.GetTypeInfo(receiver).Nullability.FlowState;
        if (flowState == NullableFlowState.NotNull
            || (flowState == NullableFlowState.None && IsKnownToExist(receiver, invocation)))
        {
            return;
        }

        string propertyName = propertySymbol.Name;
        string elementTypeName = elementType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

        // The message names the element type minimally (Header); the code fix needs a name that
        // resolves wherever the fix is applied, so it is also recorded fully qualified
        // (global::WebDriverBiDi.Network.Header) for the fix to insert and let the host simplify.
        ImmutableDictionary<string, string?> properties = ImmutableDictionary.CreateRange(
            new KeyValuePair<string, string?>[]
            {
                new("PropertyName", propertyName),
                new("ElementTypeName", elementTypeName),
                new(ElementTypeFullNamePropertyName, elementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)),
            });

        Diagnostic diagnostic = Diagnostic.Create(
            Rule,
            memberAccess.Expression.GetLocation(),
            properties,
            elementTypeName,
            propertyName);

        context.ReportDiagnostic(diagnostic);
    }

    /// <summary>
    /// Determines whether the list exists when an invocation runs, because of an assignment or a null test before or
    /// around it in the same function.
    /// </summary>
    /// <param name="receiver">The receiver of the invocation.</param>
    /// <param name="invocation">The invocation.</param>
    /// <returns><see langword="true"/> if the list exists; otherwise <see langword="false"/>.</returns>
    private static bool IsKnownToExist(ExpressionSyntax receiver, InvocationExpressionSyntax invocation)
    {
        SyntaxNode child = invocation;
        for (SyntaxNode? current = invocation.Parent; current is not (null or BaseTypeDeclarationSyntax) && AnalyzerSymbolHelpers.DoesNotBeginNestedFunction(current); child = current, current = current.Parent)
        {
            if (current is IfStatementSyntax ifStatement
                && ((ifStatement.Statement == child && TestsNotNull(ifStatement.Condition, receiver))
                    || (ifStatement.Else == child && TestsNull(ifStatement.Condition, receiver))))
            {
                return true;
            }

            // The nearest earlier statement that settles the question does so for the code after it.
            bool? existsBefore = AnalyzerSymbolHelpers.GetStatements(current)
                .TakeWhile(statement => !statement.Span.Contains(invocation.Span))
                .Reverse()
                .Select(statement => ExistsAfter(statement, receiver))
                .FirstOrDefault(exists => exists is not null);
            if (existsBefore is not null)
            {
                return existsBefore.Value;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether the list exists for the code that follows a statement.
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <param name="receiver">The receiver of the invocation.</param>
    /// <returns>
    /// <see langword="true"/> if the statement assigns a list, tests for one, or never goes on; <see langword="false"/>
    /// if it assigns a value that may be null; <see langword="null"/> if it does not settle the question.
    /// </returns>
    private static bool? ExistsAfter(StatementSyntax statement, ExpressionSyntax receiver)
    {
        switch (statement)
        {
            case ReturnStatementSyntax or ThrowStatementSyntax or BreakStatementSyntax or ContinueStatementSyntax:
                return true;
            case ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment } when SyntaxFactory.AreEquivalent(assignment.Left, receiver):
                return IsListAssignment(assignment);
            case LocalDeclarationStatementSyntax declaration when IsInitializedByDeclaration(receiver, declaration):
                return true;
            case BlockSyntax block:
                return block.Statements.Reverse().Select(inner => ExistsAfter(inner, receiver)).FirstOrDefault(exists => exists is not null);
            case IfStatementSyntax ifStatement:
                bool existsAfterThen = TestsNotNull(ifStatement.Condition, receiver) || ExistsAfter(ifStatement.Statement, receiver) == true;
                bool existsAfterElse = TestsNull(ifStatement.Condition, receiver) || (ifStatement.Else is { } elseClause && ExistsAfter(elseClause.Statement, receiver) == true);
                return existsAfterThen && existsAfterElse ? true : null;
            default:
                return null;
        }
    }

    // Another variable or property may itself be null. A call that builds a list, items.ToList() say, is taken to
    // return one.
    private static bool IsListAssignment(AssignmentExpressionSyntax assignment)
    {
        return assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression)
            || AnalyzerSymbolHelpers.Unwrap(assignment.Right) is not (IdentifierNameSyntax or MemberAccessExpressionSyntax or LiteralExpressionSyntax or DefaultExpressionSyntax);
    }

    /// <summary>
    /// Determines whether a declaration's object initializer assigns the receiver a list:
    /// <c>var parameters = new SetExtraHeadersCommandParameters() { Headers = new List&lt;Header&gt;() };</c>.
    /// </summary>
    /// <param name="receiver">The receiver of the invocation, <c>parameters.Headers</c>.</param>
    /// <param name="declaration">The earlier declaration.</param>
    /// <returns><see langword="true"/> if the declaration initializes the property with a list; otherwise <see langword="false"/>.</returns>
    private static bool IsInitializedByDeclaration(ExpressionSyntax receiver, LocalDeclarationStatementSyntax declaration)
    {
        return receiver is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax local, Name: var property }
            && declaration.Declaration.Variables.Any(variable => variable.Identifier.ValueText == local.Identifier.ValueText
                && variable.Initializer?.Value is BaseObjectCreationExpressionSyntax { Initializer: { } initializer }
                && initializer.Expressions.OfType<AssignmentExpressionSyntax>().Any(assignment =>
                    assignment.Left is IdentifierNameSyntax assigned
                    && assigned.Identifier.ValueText == property.Identifier.ValueText
                    && IsListAssignment(assignment)));
    }

    // Whether the receiver is certainly not null where the condition is true.
    private static bool TestsNotNull(ExpressionSyntax condition, ExpressionSyntax receiver)
    {
        return condition switch
        {
            ParenthesizedExpressionSyntax parenthesized => TestsNotNull(parenthesized.Expression, receiver),
            BinaryExpressionSyntax logicalAnd when logicalAnd.IsKind(SyntaxKind.LogicalAndExpression) => TestsNotNull(logicalAnd.Left, receiver) || TestsNotNull(logicalAnd.Right, receiver),
            BinaryExpressionSyntax notEquals when notEquals.IsKind(SyntaxKind.NotEqualsExpression) => ComparesToNull(notEquals, receiver),
            IsPatternExpressionSyntax isPattern => SyntaxFactory.AreEquivalent(isPattern.Expression, receiver)
                && (isPattern.Pattern is RecursivePatternSyntax || (isPattern.Pattern is UnaryPatternSyntax negation && IsNullPattern(negation.Pattern))),
            _ => false,
        };
    }

    // Whether the receiver is certainly not null where the condition is false.
    private static bool TestsNull(ExpressionSyntax condition, ExpressionSyntax receiver)
    {
        return condition switch
        {
            ParenthesizedExpressionSyntax parenthesized => TestsNull(parenthesized.Expression, receiver),
            BinaryExpressionSyntax logicalOr when logicalOr.IsKind(SyntaxKind.LogicalOrExpression) => TestsNull(logicalOr.Left, receiver) || TestsNull(logicalOr.Right, receiver),
            BinaryExpressionSyntax equals when equals.IsKind(SyntaxKind.EqualsExpression) => ComparesToNull(equals, receiver),
            IsPatternExpressionSyntax isPattern => SyntaxFactory.AreEquivalent(isPattern.Expression, receiver) && IsNullPattern(isPattern.Pattern),
            _ => false,
        };
    }

    private static bool ComparesToNull(BinaryExpressionSyntax comparison, ExpressionSyntax receiver)
    {
        return (SyntaxFactory.AreEquivalent(comparison.Left, receiver) && comparison.Right.IsKind(SyntaxKind.NullLiteralExpression))
            || (SyntaxFactory.AreEquivalent(comparison.Right, receiver) && comparison.Left.IsKind(SyntaxKind.NullLiteralExpression));
    }

    private static bool IsNullPattern(PatternSyntax pattern)
    {
        return pattern is ConstantPatternSyntax { Expression: var constant } && constant.IsKind(SyntaxKind.NullLiteralExpression);
    }

    private static ITypeSymbol? GetNullableListElementType(ITypeSymbol? type)
    {
        // List<T>?, IList<T>? or ICollection<T>?
        return type is INamedTypeSymbol namedTypeSymbol
            && CollectionTypeNames.Contains(namedTypeSymbol.OriginalDefinition.Name)
            && namedTypeSymbol.TypeArguments.Length == 1
            && IsNullableType(namedTypeSymbol)
            ? namedTypeSymbol.TypeArguments[0]
            : null;
    }

    private static bool IsNullableType(ITypeSymbol type)
    {
        return type.NullableAnnotation == NullableAnnotation.Annotated;
    }
}
