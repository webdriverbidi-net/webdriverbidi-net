// <copyright file="CompletedTaskReader.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT License.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Determines whether a task a handler reads is certainly complete where it is read, so that reading its result cannot
/// block.
/// </summary>
internal sealed class CompletedTaskReader
{
    private readonly SyntaxNode handlerBody;
    private readonly SemanticModel semanticModel;

    /// <summary>
    /// Initializes a new instance of the <see cref="CompletedTaskReader"/> class.
    /// </summary>
    /// <param name="handlerBody">The body of the handler.</param>
    /// <param name="semanticModel">The semantic model for the body.</param>
    internal CompletedTaskReader(SyntaxNode handlerBody, SemanticModel semanticModel)
    {
        this.handlerBody = handlerBody;
        this.semanticModel = semanticModel;
    }

    /// <summary>
    /// Determines whether a task is certainly complete: it is what <c>Task.WhenAny</c> gave, a condition on the way to it
    /// establishes its completion, or an earlier statement on the same path awaits it.
    /// </summary>
    /// <param name="task">The expression that reads the task.</param>
    /// <returns><see langword="true"/> if the task is complete; otherwise <see langword="false"/>.</returns>
    internal bool IsComplete(ExpressionSyntax task)
    {
        return this.IsComplete(task, followsConditions: true);
    }

    private static bool IsNamed(ExpressionSyntax? expression, string taskName)
    {
        return expression is not null && AnalyzerSymbolHelpers.Unwrap(expression) is IdentifierNameSyntax identifier && identifier.Identifier.ValueText == taskName;
    }

    private static bool IsCompletionTest(ExpressionSyntax operand, string taskName)
    {
        return operand is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "IsCompleted" or "IsCompletedSuccessfully" } property
            && IsNamed(property.Expression, taskName);
    }

    // Only an await the statement makes unconditionally: as its expression, or as the value of a declaration or an assignment.
    private static bool CompletesTask(StatementSyntax statement, string taskName)
    {
        return statement switch
        {
            ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment } => CompletesTask(assignment.Right, taskName, IsNamed(assignment.Left, taskName)),
            ExpressionStatementSyntax expressionStatement => CompletesTask(expressionStatement.Expression, taskName, false),
            LocalDeclarationStatementSyntax declaration => declaration.Declaration.Variables.Any(variable =>
                variable.Initializer is not null && CompletesTask(variable.Initializer.Value, taskName, variable.Identifier.ValueText == taskName)),
            _ => false,
        };
    }

    private static bool CompletesTask(ExpressionSyntax value, string taskName, bool isGivenToTask)
    {
        if (GetAwaited(value) is not { } awaited)
        {
            return false;
        }

        // Task.WhenAny completes when one of its tasks does, so it says which only through the task it gives.
        return AnalyzerSymbolHelpers.Unwrap(awaited) switch
        {
            InvocationExpressionSyntax call when AnalyzerSymbolHelpers.GetInvokedMethodName(call) == "WhenAll" => GetTasks(call).Any(task => IsNamed(task, taskName)),
            InvocationExpressionSyntax call when AnalyzerSymbolHelpers.GetInvokedMethodName(call) == "WhenAny" => isGivenToTask || GetTasks(call).All(task => IsNamed(task, taskName)),
            _ => IsNamed(awaited, taskName),
        };
    }

    // await task.ConfigureAwait(false) completes the task as await task does.
    private static ExpressionSyntax? GetAwaited(ExpressionSyntax value)
    {
        return AnalyzerSymbolHelpers.Unwrap(value) is AwaitExpressionSyntax awaitExpression ? AnalyzerSymbolHelpers.UnwrapConfigureAwait(awaitExpression.Expression) : null;
    }

    // The tasks a call is given, as arguments or in one collection; null stands for those a spread adds.
    private static IEnumerable<ExpressionSyntax?> GetTasks(InvocationExpressionSyntax call)
    {
        return call.ArgumentList.Arguments.SelectMany(argument => argument.Expression switch
        {
            CollectionExpressionSyntax collection => collection.Elements.Select(element => (element as ExpressionElementSyntax)?.Expression),
            ImplicitArrayCreationExpressionSyntax array => array.Initializer.Expressions,
            ArrayCreationExpressionSyntax { Initializer: { } initializer } => initializer.Expressions,
            _ => (IEnumerable<ExpressionSyntax?>)[argument.Expression],
        });
    }

    private bool IsComplete(ExpressionSyntax task, bool followsConditions)
    {
        if (GetAwaited(task) is { } awaited)
        {
            return AnalyzerSymbolHelpers.Unwrap(awaited) is InvocationExpressionSyntax call && AnalyzerSymbolHelpers.GetInvokedMethodName(call) == "WhenAny";
        }

        if (AnalyzerSymbolHelpers.Unwrap(task) is not IdentifierNameSyntax identifier)
        {
            return false;
        }

        string taskName = identifier.Identifier.ValueText;
        SyntaxNode child = task;
        for (SyntaxNode ancestor = task.Parent!; ancestor != this.handlerBody.Parent; child = ancestor, ancestor = ancestor.Parent!)
        {
            SyntaxList<StatementSyntax> statements = ancestor switch
            {
                BlockSyntax block => block.Statements,
                SwitchSectionSyntax section => section.Statements,
                _ => default,
            };
            if (statements.TakeWhile(statement => statement != child).Any(statement => CompletesTask(statement, taskName) || (followsConditions && this.LeavesUnlessComplete(statement, taskName)))
                || (followsConditions && this.IsGuarded(ancestor, child, taskName)))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsGuarded(SyntaxNode ancestor, SyntaxNode child, string taskName)
    {
        return ancestor switch
        {
            IfStatementSyntax ifStatement => (ifStatement.Statement == child && this.EstablishesCompletion(ifStatement.Condition, true, taskName))
                || (ifStatement.Else == child && this.EstablishesCompletion(ifStatement.Condition, false, taskName)),
            ConditionalExpressionSyntax conditional => (conditional.WhenTrue == child && this.EstablishesCompletion(conditional.Condition, true, taskName))
                || (conditional.WhenFalse == child && this.EstablishesCompletion(conditional.Condition, false, taskName)),
            BinaryExpressionSyntax logical when logical.IsKind(SyntaxKind.LogicalAndExpression) || logical.IsKind(SyntaxKind.LogicalOrExpression)
                => logical.Right == child && this.EstablishesCompletion(logical.Left, logical.IsKind(SyntaxKind.LogicalAndExpression), taskName),
            _ => false,
        };
    }

    // if (!task.IsCompleted) return;
    private bool LeavesUnlessComplete(StatementSyntax statement, string taskName)
    {
        // The analysis is null only for a model of a language other than C#.
        return statement is IfStatementSyntax { Else: null } ifStatement
            && this.EstablishesCompletion(ifStatement.Condition, false, taskName)
            && !this.semanticModel.AnalyzeControlFlow(ifStatement.Statement)!.EndPointIsReachable;
    }

    /// <summary>
    /// Determines whether a task is complete where a condition is known to hold, or not to.
    /// </summary>
    private bool EstablishesCompletion(ExpressionSyntax condition, bool holds, string taskName)
    {
        return AnalyzerSymbolHelpers.GetLogicalOperands(condition, holds ? SyntaxKind.LogicalAndExpression : SyntaxKind.LogicalOrExpression).Any(operand => operand switch
        {
            PrefixUnaryExpressionSyntax negation => !holds && IsCompletionTest(AnalyzerSymbolHelpers.Unwrap(negation.Operand), taskName),

            // The task that a wait with a timeout ended with: await Task.WhenAny(task, Task.Delay(timeout)) == task.
            BinaryExpressionSyntax comparison => comparison.IsKind(holds ? SyntaxKind.EqualsExpression : SyntaxKind.NotEqualsExpression)
                && ((IsNamed(comparison.Left, taskName) && this.IsComplete(comparison.Right, followsConditions: false))
                    || (IsNamed(comparison.Right, taskName) && this.IsComplete(comparison.Left, followsConditions: false))),
            _ => holds && IsCompletionTest(operand, taskName),
        });
    }
}
