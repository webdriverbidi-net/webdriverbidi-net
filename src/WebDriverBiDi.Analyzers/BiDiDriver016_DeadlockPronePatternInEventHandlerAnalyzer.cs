// <copyright file="BiDiDriver016_DeadlockPronePatternInEventHandlerAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects deadlock-prone synchronization patterns in event handlers passed to AddObserver.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver016_DeadlockPronePatternInEventHandlerAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI016";

    private const string Category = "Reliability";

    private static readonly LocalizableString Title = "Avoid deadlock-prone synchronization patterns in event handlers";

    private static readonly LocalizableString MessageFormat = "Deadlock-prone pattern '{0}' detected in event handler. This can cause deadlocks in async contexts. Consider using async alternatives or ObservableEventHandlerOptions.RunHandlerAsynchronously.";

    private static readonly LocalizableString Description = "Synchronization primitives like lock statements, Monitor.Enter, SemaphoreSlim.Wait(), WaitHandle.WaitOne(), or SynchronizationContext.Send() in async event handlers can cause deadlocks. Use async alternatives (SemaphoreSlim.WaitAsync, async/await patterns) or configure the handler to run asynchronously with RunHandlerAsynchronously option.";

    private static readonly LocalizableString BeforeFirstAwaitMessageFormat = "Deadlock-prone pattern '{0}' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi016");

    // Same ID, category and severity as Rule, so release tracking is unchanged; used when the option is
    // present and the pattern still runs on the dispatching thread.
    private static readonly DiagnosticDescriptor BeforeFirstAwaitRule = new(
        DiagnosticId,
        Title,
        BeforeFirstAwaitMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi016");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule, BeforeFirstAwaitRule);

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

        // The receiver may be reached through a conditional access: observable?.AddObserver(handler).
        if (AnalyzerSymbolHelpers.GetInvokedName(invocation)?.Identifier.ValueText != "AddObserver")
        {
            return;
        }

        IMethodSymbol? methodSymbol = context.SemanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
        if (methodSymbol == null || !AnalyzerSymbolHelpers.IsObservableEventMethod(methodSymbol))
        {
            return;
        }

        if (!AnalyzerSymbolHelpers.IsLibraryTypeNamed(methodSymbol.ReturnType, "EventObserver"))
        {
            return;
        }

        // The library runs a Func<T, Task> handler on the dispatching thread up to its first await
        // whatever the option says; only an Action<T> handler is queued whole.
        bool optionPresent = AnalyzerSymbolHelpers.HasRunHandlerAsynchronouslyOption(context, invocation);
        if (optionPresent && AnalyzerSymbolHelpers.IsBoundToActionOverload(methodSymbol))
        {
            return;
        }

        ArgumentSyntax? handlerArgument = AnalyzerSymbolHelpers.GetArgumentForParameter(invocation, methodSymbol, "handler");
        if (handlerArgument == null)
        {
            return;
        }

        // A handler written under a cast or in parentheses is the same handler.
        ExpressionSyntax handler = AnalyzerSymbolHelpers.PeelParenthesesAndCasts(handlerArgument.Expression);
        bool isAsyncHandler = IsAsyncHandler(handler);
        if (!isAsyncHandler)
        {
            return;
        }

        // IsAsyncHandler above only returns true for async lambdas, whose Body is
        // always non-null, so GetHandlerBody is guaranteed to return a non-null body here.
        SyntaxNode handlerBody = AnalyzerSymbolHelpers.GetHandlerBody(context, handler)!;

        Func<SyntaxNode, bool> runsBeforeFirstYield = AnalyzerSymbolHelpers.GetRunsBeforeFirstYield(handlerBody);
        IEnumerable<HandlerOperation> deadlockPatterns = FindDeadlockPronePatterns(context, handlerBody);
        foreach (HandlerOperation pattern in deadlockPatterns)
        {
            bool beforeFirstYield = runsBeforeFirstYield(pattern.Node);
            if (optionPresent && !beforeFirstYield)
            {
                continue;
            }

            Diagnostic diagnostic = Diagnostic.Create(optionPresent ? BeforeFirstAwaitRule : Rule, pattern.Node.GetLocation(), pattern.Name);
            context.ReportDiagnostic(diagnostic);
        }
    }

    private static bool IsAsyncHandler(ExpressionSyntax expression)
    {
        // Every inline handler form carries its async keyword on this base type, so matching it covers
        // anonymous methods (delegate (…) { … }) as well as both lambda spellings.
        return expression switch
        {
            AnonymousFunctionExpressionSyntax anonymousFunction => anonymousFunction.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword),
            _ => false,
        };
    }

    private static IEnumerable<HandlerOperation> FindDeadlockPronePatterns(
        SyntaxNodeAnalysisContext context,
        SyntaxNode handlerBody)
    {
        List<HandlerOperation> patterns = [];

        // Do not descend into a nested lambda, anonymous method or local function: its body runs only
        // when that delegate is invoked, not on the dispatching thread that this rule is about. An expression
        // body is itself the operation.
        IEnumerable<LockStatementSyntax> lockStatements = handlerBody.DescendantNodesAndSelf(AnalyzerSymbolHelpers.DoesNotBeginNestedFunction)
            .OfType<LockStatementSyntax>();

        foreach (LockStatementSyntax lockStmt in lockStatements)
        {
            patterns.Add(new HandlerOperation(lockStmt, "lock statement"));
        }

        IEnumerable<InvocationExpressionSyntax> invocations = handlerBody.DescendantNodesAndSelf(AnalyzerSymbolHelpers.DoesNotBeginNestedFunction)
            .OfType<InvocationExpressionSyntax>();

        foreach (InvocationExpressionSyntax invocation in invocations)
        {
            IMethodSymbol? methodSymbol = context.SemanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            if (methodSymbol == null)
            {
                continue;
            }

            // A wait given an explicit zero timeout returns at once, whether or not it acquired anything, so it cannot
            // deadlock the handler it runs in.
            if (GetDeadlockPronePattern(methodSymbol) is { } pattern
                && !AnalyzerSymbolHelpers.HasZeroTimeoutArgument(context.SemanticModel, invocation, methodSymbol))
            {
                patterns.Add(new HandlerOperation(invocation, pattern));
            }
        }

        return patterns;
    }

    /// <summary>
    /// Gets the name a synchronization method is reported under, when it is one of the deadlock-prone patterns.
    /// </summary>
    /// <param name="methodSymbol">The method an invocation binds to.</param>
    /// <returns>The pattern name, or <see langword="null"/> when the method is not a deadlock-prone pattern.</returns>
    private static string? GetDeadlockPronePattern(IMethodSymbol methodSymbol)
    {
        string containingTypeName = methodSymbol.ContainingType.Name;
        string methodName = methodSymbol.Name;

        // As for BIDI007: these are framework primitives, and a user type of the same name is not one.
        string containingNamespace = methodSymbol.ContainingType.ContainingNamespace.ToDisplayString();
        if (containingNamespace is not ("System.Threading" or "System.Threading.Tasks"))
        {
            return null;
        }

        // TryEnter(object) takes the lock or returns at once, so only the overloads that wait for a
        // timeout can deadlock.
        if (containingTypeName == "Monitor"
            && (methodName == "Enter" || (methodName == "TryEnter" && AnalyzerSymbolHelpers.HasTimeoutParameter(methodSymbol))))
        {
            return $"Monitor.{methodName}";
        }

        if (containingTypeName == "SemaphoreSlim" && methodName == "Wait")
        {
            return "SemaphoreSlim.Wait";
        }

        // WaitOne is declared on WaitHandle, so a call through any of its derived types
        // (Mutex, Semaphore, ManualResetEvent, AutoResetEvent, ...) binds to a method
        // symbol whose containing type is WaitHandle; matching the base type name covers
        // them all. ManualResetEventSlim and CountdownEvent are not WaitHandles and
        // declare their own blocking Wait methods, so they are matched by name.
        if (containingTypeName == "WaitHandle" && methodName == "WaitOne")
        {
            return "WaitHandle.WaitOne";
        }

        if ((containingTypeName == "ManualResetEventSlim" || containingTypeName == "CountdownEvent") && methodName == "Wait")
        {
            return $"{containingTypeName}.{methodName}";
        }

        if (containingTypeName == "SynchronizationContext" && methodName == "Send")
        {
            return "SynchronizationContext.Send";
        }

        if (containingTypeName == "Task" && (methodName == "WaitAll" || methodName == "WaitAny"))
        {
            return $"Task.{methodName}";
        }

        return null;
    }
}
