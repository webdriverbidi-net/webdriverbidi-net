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
        // is off and gives no flow state, when an earlier statement of an enclosing block assigns it a list, the object
        // initializer of an earlier declaration or assignment does, or a null test guards the call or leaves before it.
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

            // The body of a loop runs only while its condition holds, or while there are elements to run it for. The
            // call returns nothing, so of what comes before the body it can only be an initializer of a for loop.
            if ((current is WhileStatementSyntax whileStatement && TestsNotNull(whileStatement.Condition, receiver))
                || (current is ForStatementSyntax { Condition: { } condition } && condition.SpanStart < child.SpanStart && TestsNotNull(condition, receiver))
                || (current is CommonForEachStatementSyntax forEachStatement && ReadsReceiver(forEachStatement.Expression, receiver)))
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
            case ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment } when SyntaxFactory.AreEquivalent(AnalyzerSymbolHelpers.Unwrap(assignment.Left), receiver):
                return IsListAssignment(assignment);
            case ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment } when InitializesList(AnalyzerSymbolHelpers.Unwrap(assignment.Left).ToString(), assignment.Right, receiver):
                return true;
            case LocalDeclarationStatementSyntax declaration when declaration.Declaration.Variables.Any(variable => InitializesList(variable.Identifier.Text, variable.Initializer?.Value, receiver)):
                return true;
            case ExpressionStatementSyntax { Expression: InvocationExpressionSyntax call } when FailsOnNull(call, receiver):
                return true;
            case BlockSyntax block:
                return ExistsAfterAll(block.Statements, receiver);
            case UsingStatementSyntax usingStatement:
                return ExistsAfter(usingStatement.Statement, receiver);
            case LockStatementSyntax lockStatement:
                return ExistsAfter(lockStatement.Statement, receiver);
            case TryStatementSyntax tryStatement:
                return (tryStatement.Finally is { } finallyClause ? ExistsAfter(finallyClause.Block, receiver) : null)
                    ?? (tryStatement.Catches.All(catchClause => ExistsAfter(catchClause.Block, receiver) == true) ? ExistsAfter(tryStatement.Block, receiver) : null);

            // The break that ends a section leads to the code after the statement.
            case SwitchStatementSyntax switchStatement:
                return AnalyzerSymbolHelpers.HasDefaultSection(switchStatement)
                    && switchStatement.Sections.All(section => ExistsAfterAll(section.Statements.Where(inner => inner is not BreakStatementSyntax), receiver) == true)
                    ? true
                    : null;
            case IfStatementSyntax ifStatement:
                bool existsAfterThen = TestsNotNull(ifStatement.Condition, receiver) || ExistsAfter(ifStatement.Statement, receiver) == true;
                bool existsAfterElse = TestsNull(ifStatement.Condition, receiver) || (ifStatement.Else is { } elseClause && ExistsAfter(elseClause.Statement, receiver) == true);
                return existsAfterThen && existsAfterElse ? true : null;
            default:
                return null;
        }
    }

    private static bool? ExistsAfterAll(IEnumerable<StatementSyntax> statements, ExpressionSyntax receiver)
    {
        return statements.Reverse().Select(statement => ExistsAfter(statement, receiver)).FirstOrDefault(exists => exists is not null);
    }

    // parameters.Headers.Clear(), or ArgumentNullException.ThrowIfNull(parameters.Headers). A call this rule reports is
    // not taken to settle the question for the next one.
    private static bool FailsOnNull(InvocationExpressionSyntax call, ExpressionSyntax receiver)
    {
        return call.Expression is MemberAccessExpressionSyntax memberAccess
            && ((!AddMethodNames.Contains(memberAccess.Name.Identifier.ValueText) && SyntaxFactory.AreEquivalent(AnalyzerSymbolHelpers.Unwrap(memberAccess.Expression), receiver))
                || (memberAccess.Name.Identifier.ValueText == "ThrowIfNull" && call.ArgumentList.Arguments.Take(1).Any(argument => SyntaxFactory.AreEquivalent(argument.Expression, receiver))));
    }

    // Another variable or property may itself be null. A call that builds a list, items.ToList() say, is taken to
    // return one.
    private static bool IsListAssignment(AssignmentExpressionSyntax assignment)
    {
        return assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression)
            || AnalyzerSymbolHelpers.Unwrap(assignment.Right) is not (IdentifierNameSyntax or MemberAccessExpressionSyntax or LiteralExpressionSyntax or DefaultExpressionSyntax);
    }

    /// <summary>
    /// Determines whether a value's object initializer assigns the receiver a list:
    /// <c>var parameters = new SetExtraHeadersCommandParameters() { Headers = new List&lt;Header&gt;() };</c>, or the same
    /// value assigned to an existing variable.
    /// </summary>
    /// <param name="owner">The variable that is given the value, as written.</param>
    /// <param name="value">The value.</param>
    /// <param name="receiver">The receiver of the invocation, <c>parameters.Headers</c>.</param>
    /// <returns><see langword="true"/> if the value initializes the property with a list; otherwise <see langword="false"/>.</returns>
    private static bool InitializesList(string owner, ExpressionSyntax? value, ExpressionSyntax receiver)
    {
        return receiver is MemberAccessExpressionSyntax { Name: var property } member
            && member.Expression.ToString() == owner
            && value is BaseObjectCreationExpressionSyntax { Initializer: { } initializer }
            && initializer.Expressions.OfType<AssignmentExpressionSyntax>().Any(assignment =>
                assignment.Left is IdentifierNameSyntax assigned
                && assigned.Identifier.ValueText == property.Identifier.ValueText
                && IsListAssignment(assignment));
    }

    // Whether the receiver is certainly not null where the condition is true.
    private static bool TestsNotNull(ExpressionSyntax condition, ExpressionSyntax receiver)
    {
        return AnalyzerSymbolHelpers.GetLogicalOperands(condition, SyntaxKind.LogicalAndExpression).Any(operand => operand switch
        {
            PrefixUnaryExpressionSyntax negation when negation.IsKind(SyntaxKind.LogicalNotExpression) => TestsNull(negation.Operand, receiver),
            BinaryExpressionSyntax either when either.IsKind(SyntaxKind.LogicalOrExpression) => AnalyzerSymbolHelpers.GetLogicalOperands(either, SyntaxKind.LogicalOrExpression).All(alternative => TestsNotNull(alternative, receiver)),
            BinaryExpressionSyntax binary => binary.Kind() switch
            {
                SyntaxKind.NotEqualsExpression => ComparesToNull(binary, receiver),

                // parameters.Headers is List<Header>
                SyntaxKind.IsExpression => ReadsReceiver(binary.Left, receiver),

                // parameters.Headers?.Count > 0: a comparison with null is false.
                SyntaxKind.GreaterThanExpression or SyntaxKind.GreaterThanOrEqualExpression or SyntaxKind.LessThanExpression or SyntaxKind.LessThanOrEqualExpression
                    => ReadsReceiver(binary.Left, receiver) || ReadsReceiver(binary.Right, receiver),

                // parameters.Headers?.Count == 1, but not a comparison with a variable, which may be null too.
                SyntaxKind.EqualsExpression => (ReadsReceiver(binary.Left, receiver) && IsNonNullLiteral(binary.Right)) || (ReadsReceiver(binary.Right, receiver) && IsNonNullLiteral(binary.Left)),
                _ => false,
            },
            IsPatternExpressionSyntax isPattern => ReadsReceiver(isPattern.Expression, receiver)
                && (MatchesNoNull(isPattern.Pattern) || (isPattern.Pattern is UnaryPatternSyntax negation && IsNullPattern(negation.Pattern))),
            _ => false,
        });
    }

    // Whether the receiver is certainly not null where the condition is false.
    private static bool TestsNull(ExpressionSyntax condition, ExpressionSyntax receiver)
    {
        return AnalyzerSymbolHelpers.GetLogicalOperands(condition, SyntaxKind.LogicalOrExpression).Any(operand => operand switch
        {
            PrefixUnaryExpressionSyntax negation when negation.IsKind(SyntaxKind.LogicalNotExpression) => TestsNotNull(negation.Operand, receiver),
            BinaryExpressionSyntax both when both.IsKind(SyntaxKind.LogicalAndExpression) => AnalyzerSymbolHelpers.GetLogicalOperands(both, SyntaxKind.LogicalAndExpression).All(alternative => TestsNull(alternative, receiver)),
            BinaryExpressionSyntax equals when equals.IsKind(SyntaxKind.EqualsExpression) => ComparesToNull(equals, receiver),
            IsPatternExpressionSyntax isPattern => ReadsReceiver(isPattern.Expression, receiver)
                && (IsNullPattern(isPattern.Pattern) || (isPattern.Pattern is UnaryPatternSyntax negation && MatchesNoNull(negation.Pattern))),
            _ => false,
        });
    }

    private static bool ComparesToNull(BinaryExpressionSyntax comparison, ExpressionSyntax receiver)
    {
        return (ReadsReceiver(comparison.Left, receiver) && comparison.Right.IsKind(SyntaxKind.NullLiteralExpression))
            || (ReadsReceiver(comparison.Right, receiver) && comparison.Left.IsKind(SyntaxKind.NullLiteralExpression));
    }

    /// <summary>
    /// Determines whether an expression is null whenever the receiver is, or fails then: the receiver itself, written
    /// with or without <c>?.</c>, or a member read from it (<c>parameters?.Headers</c>, <c>parameters.Headers?.Count</c>).
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="receiver">The receiver of the invocation.</param>
    /// <returns><see langword="true"/> if a value other than null shows that the receiver is not null; otherwise <see langword="false"/>.</returns>
    private static bool ReadsReceiver(ExpressionSyntax expression, ExpressionSyntax receiver)
    {
        ExpressionSyntax read = AnalyzerSymbolHelpers.Unwrap(expression);
        if (read is not (IdentifierNameSyntax or MemberAccessExpressionSyntax or ConditionalAccessExpressionSyntax))
        {
            return false;
        }

        List<string> receiverTokens = GetAccessTokens(receiver);
        return GetAccessTokens(read).Take(receiverTokens.Count).SequenceEqual(receiverTokens);
    }

    private static List<string> GetAccessTokens(ExpressionSyntax expression)
    {
        return expression.DescendantTokens().Where(token => token.Parent is not ConditionalAccessExpressionSyntax).Select(token => token.ValueText).ToList();
    }

    private static bool IsNonNullLiteral(ExpressionSyntax expression)
    {
        return expression is LiteralExpressionSyntax && !expression.IsKind(SyntaxKind.NullLiteralExpression) && !expression.IsKind(SyntaxKind.DefaultLiteralExpression);
    }

    // A type, property or relational pattern never matches null.
    private static bool MatchesNoNull(PatternSyntax pattern)
    {
        return pattern is TypePatternSyntax or DeclarationPatternSyntax or RecursivePatternSyntax or RelationalPatternSyntax;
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
