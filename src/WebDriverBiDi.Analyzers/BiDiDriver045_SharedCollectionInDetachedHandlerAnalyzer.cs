// <copyright file="BiDiDriver045_SharedCollectionInDetachedHandlerAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects a captured, non-thread-safe collection mutated by a handler registered with
/// RunHandlerAsynchronously.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver045_SharedCollectionInDetachedHandlerAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI045";

    private const string Category = "Reliability";

    private static readonly LocalizableString Title = "Shared collection mutated by a concurrently running handler";

    private static readonly LocalizableString MessageFormat = "'{0}' is a {1} captured by a handler registered with 'ObservableEventHandlerOptions.RunHandlerAsynchronously', whose invocations can run concurrently; '{2}' is not thread-safe. Use a concurrent collection, or guard every access to it with a lock.";

    private static readonly LocalizableString Description = "With RunHandlerAsynchronously the handler for one event can still be running when the next event arrives, so two invocations can mutate a captured collection at once. The System.Collections.Generic collections do not support that.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi045");

    private static readonly HashSet<string> CollectionTypeNames = new(StringComparer.Ordinal)
    {
        "List", "Dictionary", "HashSet", "Queue", "Stack", "LinkedList", "SortedDictionary", "SortedList", "SortedSet",
    };

    private static readonly HashSet<string> MutatingMethodNames = new(StringComparer.Ordinal)
    {
        "Add", "AddAfter", "AddBefore", "AddRange", "AddFirst", "AddLast", "Clear", "Dequeue", "Enqueue", "ExceptWith", "Insert", "InsertRange",
        "IntersectWith", "Pop", "Push", "Remove", "RemoveAll", "RemoveAt", "RemoveFirst", "RemoveLast", "RemoveRange",
        "RemoveWhere", "Reverse", "Sort", "SymmetricExceptWith", "TryAdd", "TryDequeue", "TryPop", "UnionWith",
    };

    // Calls that suggest the handler serializes its own work some other way than a lock statement. Task has a Wait and a
    // WaitAsync too, which do not. The async lock types of other libraries use Lock, LockAsync and EnterAsync.
    private static readonly string[] SynchronizationMethodNames = ["Enter", "EnterAsync", "TryEnter", "EnterScope", "EnterUpgradeableReadLock", "EnterWriteLock", "Lock", "LockAsync", "TryEnterUpgradeableReadLock", "TryEnterWriteLock", "Wait", "WaitAsync", "WaitOne"];

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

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
        // reported once.
        HashSet<SyntaxNode> reported = [];
        foreach (InvocationExpressionSyntax invocation in context.Node.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            AnalyzeInvocation(context, invocation, reported);
        }
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation, HashSet<SyntaxNode> reported)
    {
        if (AnalyzerSymbolHelpers.GetInvokedName(invocation)?.Identifier.ValueText != "AddObserver"
            || context.SemanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol methodSymbol
            || !AnalyzerSymbolHelpers.IsObservableEventMethod(methodSymbol)
            || !HasRunHandlerAsynchronouslyOption(context, invocation))
        {
            return;
        }

        // Only a lambda captures the locals of the member that registers it. Both overloads require the handler.
        ExpressionSyntax handlerExpression = AnalyzerSymbolHelpers.UnwrapHandler(
            AnalyzerSymbolHelpers.GetArgumentForParameter(invocation, methodSymbol, "handler")!.Expression);
        AnonymousFunctionExpressionSyntax? handler = handlerExpression as AnonymousFunctionExpressionSyntax
            ?? AnalyzerSymbolHelpers.GetLambdaHeldInLocal(context.SemanticModel, handlerExpression);
        if (handler is null)
        {
            return;
        }

        // The library queues an Action<T> handler to the thread pool whole. Of a Task-returning handler it detaches
        // only the returned task, so what an async handler runs before any await runs on the dispatching thread, one
        // event at a time, and a handler that is not async runs there entirely.
        Func<SyntaxNode, bool> mayOverlap = _ => true;
        if (!AnalyzerSymbolHelpers.IsBoundToActionOverload(methodSymbol))
        {
            if (!handler.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword))
            {
                return;
            }

            mayOverlap = AnalyzerSymbolHelpers.GetMayRunAfterYield(handler.Body);
        }

        List<SyntaxNode> nodes = handler.Body.DescendantNodesAndSelf(AnalyzerSymbolHelpers.DoesNotBeginNestedFunction).ToList();
        if (nodes.OfType<InvocationExpressionSyntax>().Any(call => AnalyzerSymbolHelpers.GetInvokedName(call) is { } name
            && SynchronizationMethodNames.Contains(name.Identifier.ValueText)
            && context.SemanticModel.GetSymbolInfo(call).Symbol?.ContainingNamespace.ToDisplayString() != "System.Threading.Tasks"))
        {
            return;
        }

        foreach (SyntaxNode node in nodes)
        {
            if (GetMutatedCollection(context.SemanticModel, node, out string operation) is { } collection
                && IsCapturedSharedCollection(context.SemanticModel, collection, handler, out ITypeSymbol? collectionType)
                && !node.Ancestors().TakeWhile(ancestor => ancestor != handler).Any(ancestor => ancestor is LockStatementSyntax)
                && mayOverlap(node)
                && reported.Add(node))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule,
                    node.GetLocation(),
                    collection.Identifier.ValueText,
                    collectionType!.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                    operation));
            }
        }
    }

    /// <summary>
    /// Determines whether an AddObserver call certainly passes the RunHandlerAsynchronously option.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="invocation">The AddObserver call.</param>
    /// <returns><see langword="true"/> if an argument is the constant option; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// An option passed through a variable may be either value, and is not read as present.
    /// </remarks>
    private static bool HasRunHandlerAsynchronouslyOption(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        return invocation.ArgumentList.Arguments.Any(argument =>
            AnalyzerSymbolHelpers.IsLibraryTypeNamed(context.SemanticModel.GetTypeInfo(argument.Expression).Type, "ObservableEventHandlerOptions")
            && context.SemanticModel.GetConstantValue(argument.Expression) is { HasValue: true, Value: 1 });
    }

    /// <summary>
    /// Gets the variable a node mutates as a collection: the receiver of a mutating method call, or of an indexer
    /// that is written to.
    /// </summary>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="node">The node.</param>
    /// <param name="operation">When this method returns a variable, the operation as the diagnostic names it.</param>
    /// <returns>The variable, or <see langword="null"/> when the node mutates none.</returns>
    private static IdentifierNameSyntax? GetMutatedCollection(SemanticModel semanticModel, SyntaxNode node, out string operation)
    {
        operation = "the indexer";
        if (node is InvocationExpressionSyntax call)
        {
            // The collection must declare the method itself: an extension method of the same name builds a new sequence,
            // and so does SortedSet<T>.Reverse, the only collection method of these names that does.
            string methodName = AnalyzerSymbolHelpers.GetInvokedName(call)?.Identifier.ValueText ?? string.Empty;
            operation = methodName + "()";
            return MutatingMethodNames.Contains(methodName)
                && semanticModel.GetSymbolInfo(call).Symbol is IMethodSymbol { MethodKind: MethodKind.Ordinary } method
                && (methodName != "Reverse" || method.ContainingType.Name == "List")
                ? AnalyzerSymbolHelpers.GetDirectReceiver(call)
                : null;
        }

        if (node is not ElementAccessExpressionSyntax elementAccess)
        {
            return null;
        }

        bool isWritten = elementAccess.Parent switch
        {
            AssignmentExpressionSyntax or ParenthesizedExpressionSyntax => AnalyzerSymbolHelpers.IsAssignedTo(elementAccess),
            PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax => elementAccess.Parent.Kind() is SyntaxKind.PreIncrementExpression
                or SyntaxKind.PreDecrementExpression
                or SyntaxKind.PostIncrementExpression
                or SyntaxKind.PostDecrementExpression,
            _ => false,
        };
        return isWritten ? AnalyzerSymbolHelpers.Unwrap(elementAccess.Expression) as IdentifierNameSyntax : null;
    }

    /// <summary>
    /// Determines whether a variable is a local or parameter declared outside the handler whose type is one of the
    /// <c>System.Collections.Generic</c> collections.
    /// </summary>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="variable">The variable.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="collectionType">When this method returns <see langword="true"/>, the variable's type.</param>
    /// <returns><see langword="true"/> if the handler's invocations share the collection; otherwise <see langword="false"/>.</returns>
    private static bool IsCapturedSharedCollection(SemanticModel semanticModel, IdentifierNameSyntax variable, AnonymousFunctionExpressionSyntax handler, out ITypeSymbol? collectionType)
    {
        ISymbol? symbol = semanticModel.GetSymbolInfo(variable).Symbol;
        collectionType = symbol switch
        {
            ILocalSymbol local => local.Type,
            IParameterSymbol parameter => parameter.Type,
            _ => null,
        };

        // A collection the handler declares is a new one on every invocation.
        return collectionType is INamedTypeSymbol namedType
            && CollectionTypeNames.Contains(namedType.Name)
            && namedType.ConstructedFrom.ToDisplayString().StartsWith("System.Collections.Generic." + namedType.Name + "<", StringComparison.Ordinal)
            && !symbol!.DeclaringSyntaxReferences.Any(reference => handler.Span.Contains(reference.Span));
    }
}
