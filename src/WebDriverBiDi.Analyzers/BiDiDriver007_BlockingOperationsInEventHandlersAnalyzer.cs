// <copyright file="BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects blocking operations in event handlers passed to AddObserver.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI007";

    private const string Category = "Performance";

    private const string HelpLinkUri = "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi007";

    private static readonly LocalizableString Title = "Avoid blocking operations in event handlers";

    private static readonly LocalizableString MessageFormat = "Blocking operation '{0}' detected in event handler. Consider using 'ObservableEventHandlerOptions.RunHandlerAsynchronously' or making the handler fully asynchronous.";

    private static readonly LocalizableString Description = "Blocking operations like Thread.Sleep(), Task.Wait(), or .Result in event handlers can cause deadlocks and performance issues. Use RunHandlerAsynchronously option for handlers with blocking operations, or refactor to be fully asynchronous.";

    private static readonly LocalizableString SynchronousBodyMessageFormat = "Blocking operation '{0}' detected in event handler. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' does not offload the synchronous body of a Task-returning handler; make the handler 'async' and await before the blocking work, or move the work into Task.Run.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: HelpLinkUri);

    // Same ID, category, and severity as Rule (release tracking is unchanged); used when the
    // RunHandlerAsynchronously option is present but the handler is a non-async Task-returning
    // delegate, so the option cannot help; the code fix converts the handler to async instead.
    private static readonly DiagnosticDescriptor SynchronousBodyRule = new(
        DiagnosticId,
        Title,
        SynchronousBodyMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: HelpLinkUri);

    private static readonly LocalizableString BeforeFirstAwaitMessageFormat = "Blocking operation '{0}' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.";

    // Same ID, category, and severity as Rule; used when the RunHandlerAsynchronously option is present and
    // the handler is async, for a blocking operation that runs before the handler's first await and so is
    // not offloaded. The code fix inserts an await of Task.Yield() at the top of the handler.
    private static readonly DiagnosticDescriptor BeforeFirstAwaitRule = new(
        DiagnosticId,
        Title,
        BeforeFirstAwaitMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: HelpLinkUri);

    private static readonly LocalizableString CollectorFilterMessageFormat = "Blocking operation '{0}' detected in a data collector filter. The filter decides whether to keep an event and runs on the thread dispatching it; it takes no handler options, so the work cannot be offloaded. Keep the filter to a test of the event data and do the work where the collected data is read.";

    // Same ID, category and severity as Rule; used for the filter of AddDataCollector, which the library
    // invokes synchronously on the dispatching thread and which has no RunHandlerAsynchronously to offer.
    private static readonly DiagnosticDescriptor CollectorFilterRule = new(
        DiagnosticId,
        Title,
        CollectorFilterMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: HelpLinkUri);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule, SynchronousBodyRule, BeforeFirstAwaitRule, CollectorFilterRule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeFile, SyntaxKind.CompilationUnit);
    }

    private static void AnalyzeFile(SyntaxNodeAnalysisContext context)
    {
        // The file is read as a whole because one handler may be registered more than once, and what it does is
        // reported once. A diagnostic is told apart by its text, which gives its place and its message.
        HashSet<string> reported = new(StringComparer.Ordinal);
        foreach (InvocationExpressionSyntax invocation in context.Node.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            AnalyzeInvocation(context, invocation, reported);
        }
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation, HashSet<string> reported)
    {
        // The receiver may be reached through a conditional access: observable?.AddObserver(handler).
        if (AnalyzerSymbolHelpers.GetInvokedName(invocation)?.Identifier.ValueText is not ("AddObserver" or "AddDataCollector"))
        {
            return;
        }

        IMethodSymbol? methodSymbol = context.SemanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
        if (methodSymbol == null || !AnalyzerSymbolHelpers.IsObservableEventMethod(methodSymbol))
        {
            return;
        }

        // A collector's filter runs on the dispatching thread exactly as a synchronous handler does: the
        // collector registers it through an observer of its own with RunHandlerSynchronously.
        bool collectorFilter = AnalyzerSymbolHelpers.IsLibraryTypeNamed(methodSymbol.ReturnType, "EventDataCollector");
        if (!collectorFilter && !AnalyzerSymbolHelpers.IsLibraryTypeNamed(methodSymbol.ReturnType, "EventObserver"))
        {
            return;
        }

        // The option moves off the dispatching thread only what runs after the handler yields. The library
        // queues an Action<T> handler to the thread pool whole, so nothing in it is reported. A non-async
        // Task-returning handler never yields, so everything in it is reported, with a message saying the
        // option cannot help; an async handler (an async lambda or an async method group) is reported for
        // what runs before its first await.
        bool optionPresent = !collectorFilter && AnalyzerSymbolHelpers.HasRunHandlerAsynchronouslyOption(context, invocation);
        if (optionPresent && AnalyzerSymbolHelpers.IsBoundToActionOverload(methodSymbol))
        {
            return;
        }

        ArgumentSyntax? handlerArgument = AnalyzerSymbolHelpers.GetArgumentForParameter(invocation, methodSymbol, collectorFilter ? "filter" : "handler");
        if (handlerArgument == null)
        {
            return;
        }

        // A handler written under a cast or in parentheses is the same handler.
        ExpressionSyntax handler = AnalyzerSymbolHelpers.UnwrapHandler(handlerArgument.Expression);
        bool asyncHandler = AnalyzerSymbolHelpers.IsAsyncHandler(context, handler);

        SyntaxNode? handlerBody = AnalyzerSymbolHelpers.GetHandlerBody(context, handler);
        if (handlerBody == null)
        {
            return;
        }

        // Synchronization primitives (lock, SemaphoreSlim.Wait, WaitHandle.WaitOne, ...) block the
        // dispatching thread of a non-async handler just as Thread.Sleep does. In an async lambda
        // they are BIDI016's deadlock-prone patterns instead, so they are left to that rule there
        // rather than reported twice on the same line.
        bool includeSynchronizationPrimitives = handler is not AnonymousFunctionExpressionSyntax anonymousFunction
            || !anonymousFunction.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword);

        // A method-group handler may be declared in another file. Its body is then queried through the
        // model for that file's tree, and the diagnostic is reported at the AddObserver argument in this
        // file rather than inside the other one, so that it appears where the handler was registered.
        SemanticModel semanticModel = AnalyzerSymbolHelpers.GetSemanticModelFor(context, handlerBody);
        bool reportAtHandlerArgument = !ReferenceEquals(semanticModel, context.SemanticModel);

        // An async handler runs on the dispatching thread only until its first await. Without the option the
        // whole handler is part of the dispatch and every blocking operation in it is reported, but the ones
        // before that await are still marked, because the code fix has to await first to move them.
        Func<SyntaxNode, bool> runsBeforeFirstYield = asyncHandler ? AnalyzerSymbolHelpers.GetRunsBeforeFirstYield(handlerBody) : static _ => true;
        DiagnosticDescriptor rule = collectorFilter ? CollectorFilterRule : !optionPresent ? Rule : asyncHandler ? BeforeFirstAwaitRule : SynchronousBodyRule;
        IEnumerable<HandlerOperation> blockingOperations = FindBlockingOperations(semanticModel, handlerBody, includeSynchronizationPrimitives);
        foreach (HandlerOperation operation in blockingOperations)
        {
            SyntaxNode node = operation.Node;
            bool beforeFirstYield = runsBeforeFirstYield(node);
            if (optionPresent && !beforeFirstYield)
            {
                continue;
            }

            Location location = reportAtHandlerArgument ? handlerArgument.GetLocation() : node.GetLocation();
            ImmutableDictionary<string, string?>? properties = asyncHandler && beforeFirstYield ? AnalyzerSymbolHelpers.RunsBeforeFirstAwaitProperties : null;
            Diagnostic diagnostic = Diagnostic.Create(rule, location, properties, operation.Name);
            if (reported.Add(diagnostic.ToString()))
            {
                context.ReportDiagnostic(diagnostic);
            }
        }
    }

    /// <summary>
    /// Finds the blocking operations in a handler body, each paired with the name to report it under.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the tree the handler body is in.</param>
    /// <param name="handlerBody">The body of the handler to search.</param>
    /// <param name="includeSynchronizationPrimitives">Whether synchronization primitives count as blocking here.</param>
    /// <returns>Each blocking operation and the name the diagnostic reports for it.</returns>
    /// <remarks>
    /// The name is taken from the bound symbol at the point the operation is recognized, rather than
    /// recovered from syntax afterwards. How a call is written varies more than its meaning does:
    /// <c>task.Wait()</c> is a member access, <c>task?.Wait()</c> a member binding, and <c>Sleep(100)</c>
    /// under a <c>using static</c> a bare name. Reading the name back off the syntax has to enumerate
    /// those shapes and fails on the ones it does not know, which for an analyzer means an exception
    /// that suppresses the whole rule for the file.
    /// </remarks>
    private static IEnumerable<HandlerOperation> FindBlockingOperations(
        SemanticModel semanticModel,
        SyntaxNode handlerBody,
        bool includeSynchronizationPrimitives)
    {
        List<HandlerOperation> blockingOps = [];

        if (includeSynchronizationPrimitives)
        {
            blockingOps.AddRange(handlerBody.DescendantNodesAndSelf(AnalyzerSymbolHelpers.DoesNotBeginNestedFunction)
                .OfType<LockStatementSyntax>()
                .Select(lockStatement => new HandlerOperation(lockStatement, "lock")));
        }

        // Do not descend into a nested lambda, anonymous method or local function: its body runs only
        // when that delegate is invoked, not on the dispatching thread. Task.Run(() => Thread.Sleep(...))
        // is the very remedy this rule recommends, so reporting inside it would flag the fix.
        IEnumerable<InvocationExpressionSyntax> invocations = handlerBody.DescendantNodesAndSelf(AnalyzerSymbolHelpers.DoesNotBeginNestedFunction)
            .OfType<InvocationExpressionSyntax>();

        foreach (InvocationExpressionSyntax invocation in invocations)
        {
            IMethodSymbol? methodSymbol = semanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            if (methodSymbol == null)
            {
                continue;
            }

            // A wait given an explicit zero timeout returns at once, whether or not it acquired anything, so it does
            // not block the thread it runs on. A sleep of zero still gives up the thread, and remains reported.
            if (IsBlockingMethod(methodSymbol, includeSynchronizationPrimitives)
                && (methodSymbol.Name == "Sleep" || !AnalyzerSymbolHelpers.HasZeroTimeoutArgument(semanticModel, invocation, methodSymbol)))
            {
                blockingOps.Add(new HandlerOperation(invocation, methodSymbol.Name + "()"));
                continue;
            }

            if (methodSymbol.Name == "GetResult" &&
                invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                memberAccess.Expression is InvocationExpressionSyntax getAwaiterCall)
            {
                IMethodSymbol? getAwaiterSymbol = semanticModel.GetSymbolInfo(getAwaiterCall).Symbol as IMethodSymbol;
                if (getAwaiterSymbol is { Name: "GetAwaiter" })
                {
                    blockingOps.Add(new HandlerOperation(invocation, methodSymbol.Name + "()"));
                    continue;
                }
            }
        }

        // task.Result, or task?.Result through a conditional access.
        IEnumerable<SimpleNameSyntax> resultNames = handlerBody.DescendantNodesAndSelf(AnalyzerSymbolHelpers.DoesNotBeginNestedFunction)
            .OfType<SimpleNameSyntax>()
            .Where(name => name.Identifier.ValueText == "Result"
                && ((name.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == name) || name.Parent is MemberBindingExpressionSyntax));

        foreach (SimpleNameSyntax resultName in resultNames)
        {
            // Task<T>.Result and ValueTask<T>.Result both block until the operation completes.
            // The namespace is part of the test: a user type named Task has a Result too.
            SyntaxNode resultAccess = resultName.Parent!;
            if (semanticModel.GetSymbolInfo(resultName).Symbol is IPropertySymbol { ContainingType: { Name: "Task" or "ValueTask" } awaitableType }
                && awaitableType.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks"
                && !IsInsideNameof(resultAccess)
                && !IsKnownComplete(resultAccess, handlerBody))
            {
                blockingOps.Add(new HandlerOperation(resultAccess, "Result"));
            }
        }

        return blockingOps;
    }

    private static ExpressionSyntax? PeelParentheses(ExpressionSyntax? expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        return expression;
    }

    private static bool IsInsideNameof(SyntaxNode node)
    {
        return node.Ancestors().OfType<InvocationExpressionSyntax>().Any(invocation => invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" });
    }

    /// <summary>
    /// Determines whether the task a <c>.Result</c> reads is certainly complete: guarded by its <c>IsCompleted</c> or
    /// <c>IsCompletedSuccessfully</c>, or awaited, alone or through <c>Task.WhenAll</c>, by an earlier statement on the
    /// same path.
    /// </summary>
    /// <param name="resultAccess">The <c>.Result</c> member access or member binding.</param>
    /// <param name="handlerBody">The handler body.</param>
    /// <returns><see langword="true"/> if reading the result cannot block; otherwise <see langword="false"/>.</returns>
    private static bool IsKnownComplete(SyntaxNode resultAccess, SyntaxNode handlerBody)
    {
        if (resultAccess is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax task })
        {
            return false;
        }

        string taskName = task.Identifier.ValueText;
        SyntaxNode child = resultAccess;
        for (SyntaxNode ancestor = resultAccess.Parent!; ancestor != handlerBody.Parent; child = ancestor, ancestor = ancestor.Parent!)
        {
            bool guarded = ancestor switch
            {
                IfStatementSyntax ifStatement => ifStatement.Statement == child && TestsCompletion(ifStatement.Condition, taskName),
                ConditionalExpressionSyntax conditional => conditional.WhenTrue == child && TestsCompletion(conditional.Condition, taskName),
                BinaryExpressionSyntax logicalAnd when logicalAnd.IsKind(SyntaxKind.LogicalAndExpression) => logicalAnd.Right == child && TestsCompletion(logicalAnd.Left, taskName),
                BlockSyntax block => block.Statements.TakeWhile(statement => statement != child).Any(statement => AwaitsTask(statement, taskName)),
                _ => false,
            };

            if (guarded)
            {
                return true;
            }
        }

        return false;
    }

    private static bool TestsCompletion(ExpressionSyntax condition, string taskName)
    {
        return PeelParentheses(condition) switch
        {
            MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax receiver, Name.Identifier.ValueText: "IsCompleted" or "IsCompletedSuccessfully" } => receiver.Identifier.ValueText == taskName,
            BinaryExpressionSyntax logicalAnd when logicalAnd.IsKind(SyntaxKind.LogicalAndExpression) => TestsCompletion(logicalAnd.Left, taskName) || TestsCompletion(logicalAnd.Right, taskName),
            _ => false,
        };
    }

    private static bool AwaitsTask(StatementSyntax statement, string taskName)
    {
        // Only an await the statement makes unconditionally: as its expression, or as a declaration's initializer.
        AwaitExpressionSyntax? await = statement switch
        {
            ExpressionStatementSyntax expressionStatement => expressionStatement.Expression as AwaitExpressionSyntax,
            LocalDeclarationStatementSyntax declaration => declaration.Declaration.Variables.Last().Initializer?.Value as AwaitExpressionSyntax,
            _ => null,
        };
        if (await is null)
        {
            return false;
        }

        // await task.ConfigureAwait(false) completes the task as await task does.
        return PeelParentheses(AnalyzerSymbolHelpers.UnwrapConfigureAwait(await.Expression)) switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText == taskName,
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "WhenAll" } } whenAll
                => whenAll.ArgumentList.Arguments.Any(argument => argument.Expression is IdentifierNameSyntax { } identifier && identifier.Identifier.ValueText == taskName),
            _ => false,
        };
    }

    private static bool IsBlockingMethod(IMethodSymbol method, bool includeSynchronizationPrimitives)
    {
        // WaitOne is declared on WaitHandle, so a call through any of its derived types (Mutex,
        // Semaphore, ManualResetEvent, AutoResetEvent, ...) binds to a method whose containing type
        // is WaitHandle. ManualResetEventSlim and CountdownEvent are not WaitHandles and declare
        // their own blocking Wait methods.
        // The containing type is matched with its namespace: a user type named Task or Monitor
        // declares methods of these names just as readily, and this rule's message would then accuse
        // code that blocks nothing.
        string containingNamespace = method.ContainingType.ContainingNamespace.ToDisplayString();
        if (containingNamespace is not ("System.Threading" or "System.Threading.Tasks"))
        {
            return false;
        }

        return (method.ContainingType.Name, method.Name) switch
        {
            ("Thread", "Sleep") or ("Thread", "Join") or ("Task", "Wait") => true,
            ("Task", "WaitAll") or ("Task", "WaitAny") => includeSynchronizationPrimitives,
            ("Monitor", "Enter") => includeSynchronizationPrimitives,
            ("Monitor", "TryEnter") => includeSynchronizationPrimitives && AnalyzerSymbolHelpers.HasTimeoutParameter(method),
            ("SemaphoreSlim", "Wait") or ("ManualResetEventSlim", "Wait") or ("CountdownEvent", "Wait") => includeSynchronizationPrimitives,
            ("WaitHandle", "WaitOne") => includeSynchronizationPrimitives,
            ("SynchronizationContext", "Send") => includeSynchronizationPrimitives,
            _ => false,
        };
    }

}
