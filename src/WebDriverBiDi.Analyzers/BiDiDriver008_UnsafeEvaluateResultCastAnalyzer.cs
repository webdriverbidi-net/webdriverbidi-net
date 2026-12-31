// <copyright file="BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects unsafe casts from EvaluateResult to EvaluateResultSuccess.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver008_UnsafeEvaluateResultCastAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI008";

    private const string Category = "Usage";

    private static readonly LocalizableString Title = "Use pattern matching or TryAs for EvaluateResult type checking";

    private static readonly LocalizableString MessageFormat = "Unsafe cast to '{0}' detected. Use pattern matching (e.g., 'if (result is {0} {1})') or TryAs (e.g., 'if (result.TryAs(out {0}? {1}))') to safely check the result type.";

    private static readonly LocalizableString Description = "EvaluateResult can be either EvaluateResultSuccess or EvaluateResultException. Direct casting without type checking can cause InvalidCastException. Use pattern matching or TryAs<T>() to safely handle both cases, or As<T>() when the result type is known, which throws a WebDriverBiDiException if it is not.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi008");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeCastExpression, SyntaxKind.CastExpression);
        context.RegisterSyntaxNodeAction(AnalyzeAsExpression, SyntaxKind.AsExpression);
    }

    private static void AnalyzeCastExpression(SyntaxNodeAnalysisContext context)
    {
        CastExpressionSyntax castExpression = (CastExpressionSyntax)context.Node;

        // A type name that does not bind, as while a qualified cast is being typed, has no symbol.
        ITypeSymbol? targetType = context.SemanticModel.GetTypeInfo(castExpression.Type).Type;
        if (targetType is null || !IsEvaluateResultDerivedType(targetType))
        {
            return;
        }

        ITypeSymbol? expressionType = context.SemanticModel.GetTypeInfo(castExpression.Expression).Type;

        // Check if the expression is of type EvaluateResult (base type)
        if (IsEvaluateResultBaseType(expressionType))
        {
            // A cast that cannot fail is not unsafe: one whose failure is caught, or one that runs
            // only after the operand's type has been established.
            if (IsInProtectedTryBlock(context, castExpression) || IsGuardedByTypeTest(context, castExpression, targetType))
            {
                return;
            }

            Diagnostic diagnostic = Diagnostic.Create(Rule, castExpression.GetLocation(), targetType.Name, GetPatternVariableName(targetType));
            context.ReportDiagnostic(diagnostic);
        }
    }

    private static void AnalyzeAsExpression(SyntaxNodeAnalysisContext context)
    {
        BinaryExpressionSyntax asExpression = (BinaryExpressionSyntax)context.Node;

        // The right operand has no type while it is still to be typed.
        ITypeSymbol? targetType = context.SemanticModel.GetTypeInfo(asExpression.Right).Type;
        if (targetType is null || !IsEvaluateResultDerivedType(targetType))
        {
            return;
        }

        ITypeSymbol? expressionType = context.SemanticModel.GetTypeInfo(asExpression.Left).Type;

        // Check if the expression is of type EvaluateResult (base type)
        if (IsEvaluateResultBaseType(expressionType))
        {
            // 'as' expressions that are followed by null checks are safer, but still not ideal
            // Report the diagnostic to suggest pattern matching
            Diagnostic diagnostic = Diagnostic.Create(Rule, asExpression.GetLocation(), targetType.Name, GetPatternVariableName(targetType));
            context.ReportDiagnostic(diagnostic);
        }
    }

    private static bool IsEvaluateResultBaseType(ITypeSymbol? type)
    {
        // The operand of a cast or 'as' can have no type (for example a null literal), so guard
        // against a null symbol rather than dereferencing it (which would surface as AD0001).
        return type is not null && type.Name == "EvaluateResult" && type.ContainingNamespace!.ToString() == "WebDriverBiDi.Script";
    }

    // EvaluateResultSuccess gives success, and EvaluateResultException gives exception.
    private static string GetPatternVariableName(ITypeSymbol targetType)
    {
        string suffix = targetType.Name.Substring("EvaluateResult".Length);
        return char.ToLowerInvariant(suffix[0]) + suffix.Substring(1);
    }

    private static bool IsEvaluateResultDerivedType(ITypeSymbol type)
    {
        if (type.Name is "EvaluateResultSuccess" or "EvaluateResultException")
        {
            return type.ContainingNamespace!.ToString() == "WebDriverBiDi.Script";
        }

        return false;
    }

    private static bool IsInProtectedTryBlock(SyntaxNodeAnalysisContext context, CastExpressionSyntax castExpression)
    {
        // A cast is protected only when it sits in the *try block* of a try statement that has a catch
        // clause able to catch an InvalidCastException. Treating any enclosing try statement as
        // protection was wrong three ways: a try/finally catches nothing at all; a catch of an
        // unrelated type (IOException, say) never sees the cast failure; and a cast inside a catch or
        // finally block of the try is not covered by that try at all.
        SyntaxNode? current = castExpression;
        while (current != null)
        {
            // Stop at a method boundary; a try statement outside it does not enclose this code.
            // A lambda body is deliberately *not* treated as a boundary here: a lambda declared and
            // invoked inside the try does run under its catch, and this rule has no way to tell that
            // apart from one stored for later, so the existing behaviour is left alone.
            if (current is MethodDeclarationSyntax or LocalFunctionStatementSyntax)
            {
                break;
            }

            if (current.Parent is TryStatementSyntax tryStatement
                && tryStatement.Block == current
                && HasCatchForInvalidCast(context, tryStatement))
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }

    /// <summary>
    /// Determines whether a try statement has a catch clause that would catch an
    /// <see cref="InvalidCastException"/>.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="tryStatement">The try statement enclosing the cast.</param>
    /// <returns><see langword="true"/> if a catch clause covers an invalid cast; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// An untyped <c>catch</c> catches everything. A typed one covers the cast when its type is
    /// <see cref="InvalidCastException"/> or one of its base types. A clause carrying a <c>when</c>
    /// filter is still treated as covering: the filter may reject at run time, but the common idiom
    /// <c>catch (Exception ex) when (ex is InvalidCastException)</c> is deliberate handling, and
    /// reporting it would be a false positive on code that already does the right thing.
    /// </remarks>
    private static bool HasCatchForInvalidCast(SyntaxNodeAnalysisContext context, TryStatementSyntax tryStatement)
    {
        INamedTypeSymbol? invalidCastException = context.Compilation.GetTypeByMetadataName("System.InvalidCastException");
        foreach (CatchClauseSyntax catchClause in tryStatement.Catches)
        {
            if (catchClause.Declaration is null)
            {
                return true;
            }

            // The clause covers the cast when the caught type is InvalidCastException itself or one
            // of its base types (SystemException, Exception, object). The walk therefore runs up
            // InvalidCastException's own chain looking for the caught type — not up the caught type's
            // chain, which would match only InvalidCastException itself and would report the ordinary
            // catch (Exception) as unprotected.
            ITypeSymbol? caughtType = context.SemanticModel.GetTypeInfo(catchClause.Declaration.Type).Type;
            for (ITypeSymbol? current = invalidCastException; current is not null; current = current.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(current, caughtType))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether the cast runs only after a test has established that the operand is of the
    /// target type, so that the cast cannot fail.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="castExpression">The cast.</param>
    /// <param name="targetType">The type the cast converts to.</param>
    /// <returns><see langword="true"/> if a type test guards the cast; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Two tests settle the type: the discriminator the library exposes for exactly this purpose,
    /// <c>result.ResultType == EvaluateResultType.Success</c> (or <c>Exception</c>), and a type test,
    /// <c>result is EvaluateResultSuccess</c>. A result is always of one of the two types, so ruling the other one out
    /// establishes the target type as well. The test guards the cast when the cast sits in the
    /// then-branch of an <c>if</c> on it or the else-branch of an <c>if</c> on its negation, in the body of a loop whose
    /// condition is it, in the true arm of a conditional expression on it or the false arm of one on its negation, on
    /// the right of an <c>&amp;&amp;</c> whose left operand is it or of an <c>||</c> whose left operand is its negation,
    /// in a <c>switch</c> section every label of which selects it, in a <c>switch</c> expression arm that selects it, or
    /// after an <c>if</c> that leaves the enclosing block (a return, throw, break or continue guard) unless it holds. A
    /// label or arm selects it by its pattern, by a <c>when</c> clause on it, which guards the
    /// section's statements or the arm's expression but not the clause itself, or by coming after a label or arm that
    /// takes every other result. The test and the cast must name the same expression.
    /// </remarks>
    private static bool IsGuardedByTypeTest(SyntaxNodeAnalysisContext context, CastExpressionSyntax castExpression, ITypeSymbol targetType)
    {
        TypeTest test = new(context.SemanticModel, castExpression.Expression, targetType);

        SyntaxNode child = castExpression;
        for (SyntaxNode? current = castExpression.Parent; current is not null; child = current, current = current.Parent)
        {
            // A guard outside the member, or outside a nested function, does not hold inside it: a
            // nested function's body runs when the delegate is invoked, not where it is written. A lambda
            // is created under the guard, though, so the guard holds in one for a variable that never changes; a
            // local function may be called before it. A query is usually enumerated under the guard it is written
            // in, so it is not a boundary.
            if (current is MethodDeclarationSyntax or LocalFunctionStatementSyntax
                || (current is AnonymousFunctionExpressionSyntax && !IsNeverAssigned(castExpression, context.SemanticModel)))
            {
                break;
            }

            bool guarded = current switch
            {
                IfStatementSyntax ifStatement when ifStatement.Statement == child => test.IsEstablishedWhen(ifStatement.Condition, true),
                IfStatementSyntax ifStatement when ifStatement.Else == child => test.IsEstablishedWhen(ifStatement.Condition, false),
                WhileStatementSyntax whileStatement when whileStatement.Statement == child => test.IsEstablishedWhen(whileStatement.Condition, true),
                ForStatementSyntax { Condition: { } condition } forStatement when forStatement.Statement == child => test.IsEstablishedWhen(condition, true),
                ConditionalExpressionSyntax conditional when conditional.WhenTrue == child => test.IsEstablishedWhen(conditional.Condition, true),
                ConditionalExpressionSyntax conditional when conditional.WhenFalse == child => test.IsEstablishedWhen(conditional.Condition, false),
                BinaryExpressionSyntax logicalAnd when logicalAnd.IsKind(SyntaxKind.LogicalAndExpression) && logicalAnd.Right == child => test.IsEstablishedWhen(logicalAnd.Left, true),
                BinaryExpressionSyntax logicalOr when logicalOr.IsKind(SyntaxKind.LogicalOrExpression) && logicalOr.Right == child => test.IsEstablishedWhen(logicalOr.Left, false),
                _ => false,
            };

            // A guard holds only while the operand keeps the value it tested: one assigned again between the guard
            // and the cast may be of the other type. Every guard further out is earlier still, and fails with it.
            if (guarded)
            {
                return !test.IsOperandAssignedBetween(current, child.SpanStart, castExpression.SpanStart);
            }

            if ((current is SwitchSectionSyntax section && test.IsEstablishedBySwitchSection(section, child))
                || (current is SwitchExpressionArmSyntax arm && test.IsEstablishedBySwitchExpressionArm(arm, child)))
            {
                return !test.IsOperandAssignedBetween(current, current.SpanStart, castExpression.SpanStart);
            }

            if (child is StatementSyntax or GlobalStatementSyntax && test.GetEarlyExitBefore(current, child) is { } earlyExit)
            {
                return !test.IsOperandAssignedBetween(current, earlyExit.Else is null ? earlyExit.Span.End : earlyExit.Condition.Span.End, castExpression.SpanStart);
            }
        }

        return false;
    }

    // Whether the operand of a cast is a local or a parameter that keeps the value it is declared with.
    private static bool IsNeverAssigned(CastExpressionSyntax castExpression, SemanticModel semanticModel)
    {
        return AnalyzerSymbolHelpers.Unwrap(castExpression.Expression) is IdentifierNameSyntax operand
            && semanticModel.GetSymbolInfo(operand).Symbol is (ILocalSymbol or IParameterSymbol) and { } variable
            && !castExpression.SyntaxTree.GetRoot().DescendantNodes().Any(node => AnalyzerSymbolHelpers.MayRebind(node, variable, semanticModel));
    }

    /// <summary>
    /// Recognizes the conditions that establish, or rule out, that a given operand is of a given
    /// <c>EvaluateResult</c>-derived type.
    /// </summary>
    private sealed class TypeTest
    {
        private const string DiscriminatorName = "ResultType";

        private readonly SemanticModel semanticModel;
        private readonly ExpressionSyntax operand;
        private readonly ITypeSymbol targetType;

        public TypeTest(SemanticModel semanticModel, ExpressionSyntax operand, ITypeSymbol targetType)
        {
            this.semanticModel = semanticModel;
            this.operand = operand;
            this.targetType = targetType;
        }

        private enum Subject
        {
            /// <summary>The operand itself, which a type pattern settles.</summary>
            Operand,

            /// <summary>The operand's <c>ResultType</c>, which a constant settles.</summary>
            Discriminator,

            /// <summary>Anything else, which settles nothing.</summary>
            Other,
        }

        /// <summary>
        /// Determines whether a condition having the given value establishes the operand's type.
        /// </summary>
        /// <param name="condition">The condition.</param>
        /// <param name="holds">Whether the condition is true.</param>
        /// <returns><see langword="true"/> if the condition establishes the type; otherwise <see langword="false"/>.</returns>
        public bool IsEstablishedWhen(ExpressionSyntax condition, bool holds)
        {
            switch (AnalyzerSymbolHelpers.Unwrap(condition))
            {
                case PrefixUnaryExpressionSyntax logicalNot:
                    return this.IsEstablishedWhen(logicalNot.Operand, !holds);

                // Both operands of a true conjunction hold, and neither of a false disjunction does, so either operand
                // is enough. Otherwise only one of them is known to have the value, whichever it is.
                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) || binary.IsKind(SyntaxKind.LogicalOrExpression):
                    IEnumerable<ExpressionSyntax> operands = AnalyzerSymbolHelpers.GetLogicalOperands(binary, binary.Kind());
                    return binary.IsKind(SyntaxKind.LogicalAndExpression) == holds
                        ? operands.Any(operand => this.IsEstablishedWhen(operand, holds))
                        : operands.All(operand => this.IsEstablishedWhen(operand, holds));

                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression):
                    bool isEqual = binary.IsKind(SyntaxKind.EqualsExpression) == holds;
                    return this.IsEstablishedByComparison(binary.Left, binary.Right, isEqual)
                        || this.IsEstablishedByComparison(binary.Right, binary.Left, isEqual);

                // The parser gives `x is Name` and `x is Qualified.Name` this shape whichever the name turns out to be,
                // a type (`result is EvaluateResultSuccess`) or a constant (`result.ResultType is EvaluateResultType.Success`).
                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.IsExpression):
                    return this.IsEstablishedByValue(this.GetSubject(binary.Left), binary.Right, holds);

                case IsPatternExpressionSyntax isPattern:
                    return this.IsEstablishedByPattern(this.GetSubject(isPattern.Expression), isPattern.Pattern, holds);

                default:
                    return false;
            }
        }

        /// <summary>
        /// Determines whether every label of a switch section selects the operand's type, either by
        /// switching on the discriminator (<c>case EvaluateResultType.Success:</c>), by a type
        /// pattern on the operand itself (<c>case EvaluateResultSuccess:</c>), or, for the section's
        /// statements, by the label's <c>when</c> clause.
        /// </summary>
        /// <param name="section">The switch section.</param>
        /// <param name="child">The child of the section that contains the cast: a label or a statement.</param>
        /// <returns><see langword="true"/> if the cast runs only for the operand's type; otherwise <see langword="false"/>.</returns>
        public bool IsEstablishedBySwitchSection(SwitchSectionSyntax section, SyntaxNode child)
        {
            // A section always belongs to a switch statement and always carries at least one label.
            // `case EvaluateResultSuccess:` parses as a case label whose value is a name, not as a
            // pattern label; it is a type test when that name resolves to the target type. A when
            // clause runs only after its label's pattern has matched, and the statements only after
            // the clause holds, so the clause guards the statements but not a cast inside itself.
            // A label is reached only when no earlier one matched, and the default label, wherever it is written, only
            // when none did.
            SwitchStatementSyntax switchStatement = (SwitchStatementSyntax)section.Parent!;
            Subject subject = this.GetSubject(switchStatement.Expression);
            bool isInStatements = child is StatementSyntax;
            List<SwitchLabelSyntax> allLabels = switchStatement.Sections.SelectMany(each => each.Labels).ToList();
            return section.Labels.All(label =>
                this.IsSelectedByLabel(subject, label, isInStatements)
                || allLabels.Where(other => label is DefaultSwitchLabelSyntax || other.SpanStart < label.SpanStart).Any(other => this.IsEstablishedByMissing(subject, other)));
        }

        private bool IsSelectedByLabel(Subject subject, SwitchLabelSyntax label, bool isInStatements)
        {
            return label switch
            {
                CaseSwitchLabelSyntax caseLabel => this.IsEstablishedByValue(subject, caseLabel.Value, true),
                CasePatternSwitchLabelSyntax patternLabel => this.IsEstablishedByPattern(subject, patternLabel.Pattern, true)
                    || (isInStatements && patternLabel.WhenClause is not null && this.IsEstablishedWhen(patternLabel.WhenClause.Condition, true)),
                _ => false,
            };
        }

        private bool IsEstablishedByMissing(Subject subject, SwitchLabelSyntax label)
        {
            // A when clause can turn away a result that the pattern matches.
            return label switch
            {
                CaseSwitchLabelSyntax caseLabel => this.IsEstablishedByValue(subject, caseLabel.Value, false),
                CasePatternSwitchLabelSyntax { WhenClause: null } patternLabel => this.IsEstablishedByPattern(subject, patternLabel.Pattern, false),
                _ => false,
            };
        }

        /// <summary>
        /// Determines whether a switch expression arm is selected only for the operand's type: by its
        /// pattern, as a switch section label is, or, for the arm's expression, by its <c>when</c> clause.
        /// </summary>
        /// <param name="arm">The switch expression arm.</param>
        /// <param name="child">The child of the arm that contains the cast: its when clause or its expression.</param>
        /// <returns><see langword="true"/> if the cast runs only for the operand's type; otherwise <see langword="false"/>.</returns>
        public bool IsEstablishedBySwitchExpressionArm(SwitchExpressionArmSyntax arm, SyntaxNode child)
        {
            // An arm always belongs to a switch expression. As in a section, the when clause runs only
            // after the pattern has matched and the expression only after the clause holds, so the
            // clause guards the expression but not a cast inside itself.
            SwitchExpressionSyntax switchExpression = (SwitchExpressionSyntax)arm.Parent!;
            Subject subject = this.GetSubject(switchExpression.GoverningExpression);
            return this.IsEstablishedByPattern(subject, arm.Pattern, true)
                || (child == arm.Expression && arm.WhenClause is not null && this.IsEstablishedWhen(arm.WhenClause.Condition, true))
                || switchExpression.Arms.TakeWhile(earlier => earlier != arm).Any(earlier => earlier.WhenClause is null && this.IsEstablishedByPattern(subject, earlier.Pattern, false));
        }

        /// <summary>
        /// Gets the last <c>if</c> before a statement in a block, a <c>switch</c> section or a top-level program that
        /// leaves it whenever the operand is not of the target type.
        /// </summary>
        /// <param name="container">The node that holds the statement.</param>
        /// <param name="statement">The statement containing the cast.</param>
        /// <returns>The early exit that guards the statement, or <see langword="null"/> if there is none.</returns>
        public IfStatementSyntax? GetEarlyExitBefore(SyntaxNode container, SyntaxNode statement)
        {
            return AnalyzerSymbolHelpers.GetStatements(container)
                .TakeWhile(preceding => preceding.SpanStart < statement.SpanStart)
                .OfType<IfStatementSyntax>()
                .LastOrDefault(guard => (this.IsEstablishedWhen(guard.Condition, false) && this.AlwaysExits(guard.Statement))
                    || (guard.Else is not null && this.IsEstablishedWhen(guard.Condition, true) && this.AlwaysExits(guard.Else.Statement)));
        }

        /// <summary>
        /// Determines whether the operand is given a new value between two positions: assigned, or passed as a
        /// <c>ref</c> or <c>out</c> argument.
        /// </summary>
        /// <param name="scope">A node that spans both positions.</param>
        /// <param name="start">The position the guard holds from.</param>
        /// <param name="end">The position of the cast.</param>
        /// <returns><see langword="true"/> if the operand may no longer hold the value the guard tested; otherwise <see langword="false"/>.</returns>
        public bool IsOperandAssignedBetween(SyntaxNode scope, int start, int end)
        {
            return scope.DescendantNodes(AnalyzerSymbolHelpers.DoesNotBeginNestedFunction).Any(node =>
                node.SpanStart >= start
                && node.Span.End <= end
                && node switch
                {
                    AssignmentExpressionSyntax assignment => this.IsOperand(assignment.Left) || AnalyzerSymbolHelpers.GetAssignedIdentifiers(assignment).Any(this.IsOperand),
                    ArgumentSyntax argument => argument.RefKindKeyword.Kind() is SyntaxKind.RefKeyword or SyntaxKind.OutKeyword && this.IsOperand(argument.Expression),
                    _ => false,
                });
        }

        private static bool IsMemberOfThis(ExpressionSyntax expression)
        {
            return expression is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax };
        }

        // The operands of a chain such as `A or B or C`, last first. It nests in its left operand, and is followed in a
        // loop because a very long one would overflow the stack.
        private static IEnumerable<PatternSyntax> GetPatternOperands(BinaryPatternSyntax pattern)
        {
            PatternSyntax current = pattern;
            while (current is BinaryPatternSyntax binary && binary.IsKind(pattern.Kind()))
            {
                yield return binary.Right;
                current = binary.Left;
            }

            yield return current;
        }

        private static bool AlwaysMatches(SubpatternSyntax subpattern)
        {
            // A nested property, { ExceptionDetails.Text: var text }, does not match when the one that holds it is null.
            return subpattern.ExpressionColon?.Expression is IdentifierNameSyntax
                && subpattern.Pattern is DiscardPatternSyntax or VarPatternSyntax { Designation: not ParenthesizedVariableDesignationSyntax };
        }

        private bool AlwaysExits(StatementSyntax statement)
        {
            // The analysis is null only for a model of a language other than C#.
            return !this.semanticModel.AnalyzeControlFlow(statement)!.EndPointIsReachable;
        }

        private bool IsOperand(ExpressionSyntax expression)
        {
            return this.IsSameExpression(expression, this.operand);
        }

        private bool IsSameExpression(ExpressionSyntax first, ExpressionSyntax second)
        {
            ExpressionSyntax left = AnalyzerSymbolHelpers.Unwrap(first);
            ExpressionSyntax right = AnalyzerSymbolHelpers.Unwrap(second);

            // this.result and result name one field, unless a local hides it.
            if (IsMemberOfThis(left) != IsMemberOfThis(right))
            {
                return (left is IdentifierNameSyntax || right is IdentifierNameSyntax)
                    && SymbolEqualityComparer.Default.Equals(this.semanticModel.GetSymbolInfo(left).Symbol, this.semanticModel.GetSymbolInfo(right).Symbol);
            }

            return left is MemberAccessExpressionSyntax leftMember && right is MemberAccessExpressionSyntax rightMember
                ? leftMember.Name.Identifier.ValueText == rightMember.Name.Identifier.ValueText && this.IsSameExpression(leftMember.Expression, rightMember.Expression)
                : SyntaxFactory.AreEquivalent(left, right);
        }

        private Subject GetSubject(ExpressionSyntax expression)
        {
            ExpressionSyntax? owner = AnalyzerSymbolHelpers.Unwrap(expression) switch
            {
                MemberAccessExpressionSyntax { Name.Identifier.ValueText: DiscriminatorName } access => access.Expression,
                ConditionalAccessExpressionSyntax { WhenNotNull: MemberBindingExpressionSyntax { Name.Identifier.ValueText: DiscriminatorName } } conditionalAccess => conditionalAccess.Expression,
                _ => null,
            };
            if (owner is not null && this.IsOperand(owner))
            {
                return Subject.Discriminator;
            }

            return this.IsOperand(expression) ? Subject.Operand : Subject.Other;
        }

        private bool IsEstablishedByComparison(ExpressionSyntax discriminator, ExpressionSyntax value, bool isEqual)
        {
            return this.GetSubject(discriminator) == Subject.Discriminator && this.IsEstablishedByValue(Subject.Discriminator, value, isEqual);
        }

        /// <summary>
        /// Determines whether the operand's type is established by its being, or not being, of a named type, or by its
        /// discriminator's being, or not being, a named constant.
        /// </summary>
        private bool IsEstablishedByValue(Subject subject, ExpressionSyntax value, bool matches)
        {
            // Success for EvaluateResultSuccess and EvaluateResultType.Success alike.
            string? named = subject switch
            {
                Subject.Operand when this.semanticModel.GetTypeInfo(value).Type is { } type && IsEvaluateResultDerivedType(type) => type.Name,
                Subject.Discriminator when this.semanticModel.GetSymbolInfo(value).Symbol is IFieldSymbol field && AnalyzerSymbolHelpers.IsLibraryTypeNamed(field.ContainingType, "EvaluateResultType") => "EvaluateResult" + field.Name,
                _ => null,
            };

            // Not being of one of the two types is being of the other, or null, which a cast accepts.
            return named is not null && (named == this.targetType.Name) == matches;
        }

        private bool IsEstablishedByPattern(Subject subject, PatternSyntax pattern, bool matches)
        {
            switch (pattern)
            {
                case ParenthesizedPatternSyntax parenthesized:
                    return this.IsEstablishedByPattern(subject, parenthesized.Pattern, matches);
                case UnaryPatternSyntax notPattern:
                    return this.IsEstablishedByPattern(subject, notPattern.Pattern, !matches);
                case BinaryPatternSyntax binary:
                    IEnumerable<PatternSyntax> operands = GetPatternOperands(binary);
                    return binary.IsKind(SyntaxKind.AndPattern) == matches
                        ? operands.Any(operand => this.IsEstablishedByPattern(subject, operand, matches))
                        : operands.All(operand => this.IsEstablishedByPattern(subject, operand, matches));

                // The bare name in `is not EvaluateResultSuccess` or `case EvaluateResultSuccess when ...:` is read by the
                // parser as a constant and bound by the compiler as a type.
                case ConstantPatternSyntax constant:
                    return this.IsEstablishedByValue(subject, constant.Expression, matches);
                case DeclarationPatternSyntax declaration:
                    return this.IsEstablishedByValue(subject, declaration.Type, matches);
                case RecursivePatternSyntax recursive when subject == Subject.Operand:
                    return this.IsEstablishedByRecursivePattern(recursive, matches);
                default:
                    return false;
            }
        }

        private bool IsEstablishedByRecursivePattern(RecursivePatternSyntax recursive, bool matches)
        {
            // Each part of a pattern that matches holds, but one that does not match may have failed on any part that can.
            List<bool> parts = recursive.ChildNodes()
                .OfType<PropertyPatternClauseSyntax>()
                .SelectMany(clause => clause.Subpatterns)
                .Where(subpattern => !AlwaysMatches(subpattern))
                .Select(subpattern => subpattern.ExpressionColon?.Expression is IdentifierNameSyntax { Identifier.ValueText: DiscriminatorName }
                    && this.IsEstablishedByPattern(Subject.Discriminator, subpattern.Pattern, matches))
                .ToList();
            if (recursive.Type is not null)
            {
                parts.Add(this.IsEstablishedByValue(Subject.Operand, recursive.Type, matches));
            }

            return matches ? parts.Contains(true) : parts.Count > 0 && !parts.Contains(false);
        }
    }
}
