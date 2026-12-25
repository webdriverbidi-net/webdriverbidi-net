// <copyright file="BiDiDriver044_SubscriptionBeforeObserverAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects a Session.SubscribeAsync() call made before the first observer is added for an event it names.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver044_SubscriptionBeforeObserverAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI044";

    private const string Category = "Reliability";

    private static readonly LocalizableString Title = "Event subscribed before its observer is added";

    private static readonly LocalizableString MessageFormat = "Event '{0}' is subscribed here before the first {1}() call for it. The remote end may send the event as soon as it is subscribed, and an event that arrives before the observer is added is lost. Add the observer before subscribing.";

    private static readonly LocalizableString Description = "The remote end starts sending an event when Session.SubscribeAsync() completes. An observer, data collector or observable subscription added afterwards misses whatever arrives in between, so add it first.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi044");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeMethodBody, AnalyzerSymbolHelpers.ExecutableBodyKinds);
    }

    private static void AnalyzeMethodBody(SyntaxNodeAnalysisContext context)
    {
        List<InvocationExpressionSyntax> invocations = AnalyzerSymbolHelpers.GetBodyDescendantNodes(context.Node).OfType<InvocationExpressionSyntax>().ToList();

        List<RemoteSubscription> remoteSubscriptions = [];
        foreach (InvocationExpressionSyntax invocation in invocations)
        {
            // A subscription whose events or driver cannot be read here is not judged.
            HashSet<string> eventNames = [];
            if (EventSubscriptionReader.GetSubscriptionParameters(context, invocation) is BaseObjectCreationExpressionSyntax objectCreation
                && EventSubscriptionReader.ExtractEventNamesFromSubscribeParameters(context, objectCreation, eventNames)
                && GetSubscribingDriver(context, invocation) is { } driver)
            {
                remoteSubscriptions.Add(new RemoteSubscription(invocation, eventNames, driver));
            }
        }

        if (remoteSubscriptions.Count == 0)
        {
            return;
        }

        List<LocalSubscription> localSubscriptions = [];
        foreach (InvocationExpressionSyntax invocation in invocations)
        {
            if (EventSubscriptionReader.ReadLocalSubscription(context, invocation) is { } subscription
                && GetDriverSymbol(context, subscription.DriverExpression) is { } driver)
            {
                localSubscriptions.Add(new LocalSubscription(subscription, driver));
            }
        }

        foreach (RemoteSubscription remote in remoteSubscriptions)
        {
            // Only calls in the same function have an order: a nested function runs when its delegate is invoked.
            SyntaxNode? function = GetEnclosingNestedFunction(remote.Invocation);
            IEnumerable<IGrouping<string, LocalSubscription>> eventsOfDriver = localSubscriptions
                .Where(local => SymbolEqualityComparer.Default.Equals(local.Driver, remote.Driver)
                    && EventSubscriptionReader.IsEventSubscribed(local.Subscription.EventName, remote.EventNames)
                    && GetEnclosingNestedFunction(local.Subscription.Invocation) == function)
                .GroupBy(local => local.Subscription.EventName);
            foreach (IGrouping<string, LocalSubscription> eventSubscriptions in eventsOfDriver)
            {
                // Something already listens once any local subscription precedes the remote one.
                if (eventSubscriptions.Any(local => local.Subscription.Invocation.SpanStart < remote.Invocation.SpanStart))
                {
                    continue;
                }

                LocalSubscription? late = eventSubscriptions.FirstOrDefault(local => MayRunAfter(remote.Invocation, local.Subscription.Invocation));
                if (late is not null && !IsReboundBetween(context, remote, late))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        Rule,
                        remote.Invocation.GetLocation(),
                        [late.Subscription.Invocation.GetLocation()],
                        eventSubscriptions.Key,
                        late.Subscription.MethodName));
                }
            }
        }
    }

    /// <summary>
    /// Gets the driver a subscription is sent through, when the call names it directly:
    /// <c>driver.Session.SubscribeAsync(...)</c> or <c>driver.ExecuteCommandAsync(...)</c>.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="subscription">The subscribing call.</param>
    /// <returns>The driver's symbol, or <see langword="null"/> when the call is made through anything else.</returns>
    private static ISymbol? GetSubscribingDriver(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax subscription)
    {
        // A call on no receiver is made inside the driver's own type.
        if (EventSubscriptionReader.GetReceiver(subscription.Expression) is not { } receiver)
        {
            return null;
        }

        if (AnalyzerSymbolHelpers.GetInvokedName(subscription)!.Identifier.ValueText == "ExecuteCommandAsync")
        {
            return GetDriverSymbol(context, receiver);
        }

        // A session module held in a local may belong to any driver.
        return EventSubscriptionReader.GetReceiver(receiver) is { } driver ? GetDriverSymbol(context, driver) : null;
    }

    /// <summary>
    /// Gets the symbol a driver expression names, when it is a plain name or a member of <c>this</c>.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="driverExpression">The expression.</param>
    /// <returns>The symbol, or <see langword="null"/> when two such expressions could not be told to name one driver.</returns>
    private static ISymbol? GetDriverSymbol(SyntaxNodeAnalysisContext context, ExpressionSyntax driverExpression)
    {
        ExpressionSyntax expression = AnalyzerSymbolHelpers.PeelParenthesesAndCasts(driverExpression);
        if (expression is PostfixUnaryExpressionSyntax nullForgiving)
        {
            expression = nullForgiving.Operand;
        }

        return expression is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax }
            && context.SemanticModel.GetSymbolInfo(expression).Symbol is (ILocalSymbol or IParameterSymbol or IFieldSymbol or IPropertySymbol) and { } symbol
            ? symbol
            : null;
    }

    private static SyntaxNode? GetEnclosingNestedFunction(SyntaxNode node)
    {
        return node.Ancestors().FirstOrDefault(ancestor => !AnalyzerSymbolHelpers.DoesNotBeginNestedFunction(ancestor));
    }

    /// <summary>
    /// Determines whether a later call can run after an earlier one in the same pass through the function.
    /// </summary>
    /// <param name="earlier">The call written first.</param>
    /// <param name="later">The call written second.</param>
    /// <returns><see langword="false"/> when the two are on paths that exclude each other; otherwise <see langword="true"/>.</returns>
    private static bool MayRunAfter(SyntaxNode earlier, SyntaxNode later)
    {
        SyntaxNode child = earlier;
        while (!child.Parent!.Span.Contains(later.Span))
        {
            // A block that returns or throws after the earlier call never reaches code outside it.
            if (child.Parent is BlockSyntax block
                && block.Statements.Any(statement => statement.SpanStart > earlier.SpanStart && statement is ReturnStatementSyntax or ThrowStatementSyntax))
            {
                return false;
            }

            child = child.Parent;
        }

        // The arms of a branching construct exclude each other; its condition runs before either.
        return child.Parent switch
        {
            IfStatementSyntax ifStatement => child == ifStatement.Condition,
            ConditionalExpressionSyntax conditional => child == conditional.Condition,
            SwitchStatementSyntax => child is not SwitchSectionSyntax,
            SwitchExpressionSyntax => child is not SwitchExpressionArmSyntax,
            _ => true,
        };
    }

    /// <summary>
    /// Determines whether the driver variable is given another value between the two calls, so that they may not
    /// be made on one driver.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="remote">The remote subscription.</param>
    /// <param name="local">The local subscription written after it.</param>
    /// <returns><see langword="true"/> if the variable is assigned between the calls; otherwise <see langword="false"/>.</returns>
    private static bool IsReboundBetween(SyntaxNodeAnalysisContext context, RemoteSubscription remote, LocalSubscription local)
    {
        return AnalyzerSymbolHelpers.GetBodyDescendantNodes(context.Node)
            .OfType<AssignmentExpressionSyntax>()
            .Any(assignment => assignment.SpanStart > remote.Invocation.SpanStart
                && assignment.SpanStart < local.Subscription.Invocation.SpanStart
                && SymbolEqualityComparer.Default.Equals(context.SemanticModel.GetSymbolInfo(assignment.Left).Symbol, remote.Driver));
    }

    /// <summary>
    /// A subscription sent to the remote end, with the events it names and the driver it is sent through.
    /// </summary>
    private sealed class RemoteSubscription
    {
        public RemoteSubscription(InvocationExpressionSyntax invocation, HashSet<string> eventNames, ISymbol driver)
        {
            this.Invocation = invocation;
            this.EventNames = eventNames;
            this.Driver = driver;
        }

        public InvocationExpressionSyntax Invocation { get; }

        public HashSet<string> EventNames { get; }

        public ISymbol Driver { get; }
    }

    /// <summary>
    /// A local subscription, with the driver whose event it observes.
    /// </summary>
    private sealed class LocalSubscription
    {
        public LocalSubscription(LocalEventSubscription subscription, ISymbol driver)
        {
            this.Subscription = subscription;
            this.Driver = driver;
        }

        public LocalEventSubscription Subscription { get; }

        public ISymbol Driver { get; }
    }
}
