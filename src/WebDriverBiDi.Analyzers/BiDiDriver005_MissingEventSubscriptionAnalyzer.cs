// <copyright file="BiDiDriver005_MissingEventSubscriptionAnalyzer.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Analyzer that detects AddObserver() calls on module events without corresponding Session.SubscribeAsync() calls.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver005_MissingEventSubscriptionAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI005";

    private const string Category = "Usage";

    private static readonly LocalizableString Title = "Missing Session.SubscribeAsync for event observer";

    private static readonly LocalizableString MessageFormat = "Event observer registered for event '{0}' but '{0}' is not included in Session.SubscribeAsync() call. Protocol events require both AddObserver() and Session.SubscribeAsync() with matching event names.";

    private static readonly LocalizableString Description = "WebDriver BiDi uses a two-part event model: AddObserver() registers a local handler, and Session.SubscribeAsync() tells the remote end to send those events. Both calls are required with matching event names.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi005");

    /// <summary>
    /// The diagnostic property naming the span of the events argument the code fix can amend, written
    /// as "start,length". Absent when the analyzed body has no amendable subscription.
    /// </summary>
    public const string EventsArgumentSpanKey = "EventsArgumentSpan";

    private static readonly LocalizableString OtherShapeMessageFormat = "A subscription to event '{0}' is registered with {1}() but '{0}' is not included in Session.SubscribeAsync() call. Protocol events require both a local subscription and Session.SubscribeAsync() with matching event names.";

    // Same ID, category and severity as Rule (release tracking is unchanged); used for the two
    // subscription shapes that are not AddObserver, whose remedy is the same but whose call is not.
    private static readonly DiagnosticDescriptor OtherShapeRule = new(
        DiagnosticId,
        Title,
        OtherShapeMessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi005");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule, OtherShapeRule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeMethodBody, AnalyzerSymbolHelpers.ExecutableBodyKinds);
    }

    private static void AnalyzeMethodBody(SyntaxNodeAnalysisContext context)
    {
        // Find all AddObserver calls on module events of a driver this body creates
        System.Collections.Generic.List<SubscriptionCall> subscriptionCalls = [];
        System.Collections.Generic.HashSet<ISymbol?>? escapedVariables = null;

        // GetBodyDescendantNodes covers block bodies, expression bodies, and top-level programs alike.
        foreach (InvocationExpressionSyntax invocation in AnalyzerSymbolHelpers.GetBodyDescendantNodes(context.Node).OfType<InvocationExpressionSyntax>())
        {
            if (EventSubscriptionReader.ReadLocalSubscription(context, invocation) is not { } subscription)
            {
                continue;
            }

            // Only a driver this body creates, and does not hand to other code, can be judged from this body. A
            // driver held in a field, received as a parameter, or returned by a call is typically subscribed where
            // it is set up (a test fixture's set-up method, say), which this body cannot see; so is a local driver
            // passed to a helper. Reporting for those would warn about a subscription that exists. A driver handed to
            // a module's constructor (driver.RegisterModule(new CustomModule(driver))) is not handed on in that sense,
            // unless the module may subscribe through it.
            escapedVariables ??= FindDriversThatMayBeSubscribedElsewhere(context.Node, context.SemanticModel);
            if (IsDriverCreatedInBody(context.SemanticModel, subscription.DriverExpression, escapedVariables))
            {
                subscriptionCalls.Add(new SubscriptionCall(invocation, subscription.EventName, subscription.MethodName, subscription.DriverExpression is IdentifierNameSyntax identifier ? context.SemanticModel.GetSymbolInfo(identifier).Symbol : null));
            }
        }

        if (subscriptionCalls.Count == 0)
        {
            return;
        }

        // Get all subscribed event names from Session.SubscribeAsync calls. When any such
        // call's parameters cannot be inspected at the call site, the subscription set is
        // unknowable and no missing-subscription warning may be reported.
        if (!TryGetRemoteSubscriptions(context, context.Node, out System.Collections.Generic.List<RemoteSubscription> remoteSubscriptions))
        {
            return;
        }

        // Report diagnostics for local subscriptions without a matching remote one
        foreach (SubscriptionCall call in subscriptionCalls)
        {
            // Only a subscription sent through the observed driver, or through one this pass cannot tell apart from
            // it, makes the remote end send that driver the event.
            System.Collections.Generic.List<RemoteSubscription> driverSubscriptions = remoteSubscriptions
                .Where(subscription => subscription.Driver is null || SymbolEqualityComparer.Default.Equals(subscription.Driver, call.Driver))
                .ToList();
            if (!driverSubscriptions.Any(subscription => EventSubscriptionReader.IsEventSubscribed(call.EventName, subscription.EventNames)))
            {
                // Hand the code fix the events argument this pass already located and validated, so the fix
                // does not repeat the search — and cannot disagree with it about which calls count or which
                // shapes can be amended.
                ImmutableDictionary<string, string?> properties = CreateDiagnosticProperties(
                    driverSubscriptions.Select(subscription => subscription.AmendableEventsArgument).FirstOrDefault(argument => argument is not null));
                Diagnostic diagnostic = call.MethodName == "AddObserver"
                    ? Diagnostic.Create(Rule, call.Invocation.GetLocation(), properties, call.EventName)
                    : Diagnostic.Create(OtherShapeRule, call.Invocation.GetLocation(), properties, call.EventName, call.MethodName);
                context.ReportDiagnostic(diagnostic);
            }
        }
    }

    /// <summary>
    /// Records the span of the events argument the code fix can amend, when this pass found one.
    /// </summary>
    /// <param name="amendableEventsArgument">The events argument, or <see langword="null"/> if there is none.</param>
    /// <returns>The diagnostic properties.</returns>
    private static ImmutableDictionary<string, string?> CreateDiagnosticProperties(ExpressionSyntax? amendableEventsArgument)
    {
        if (amendableEventsArgument is null)
        {
            return ImmutableDictionary<string, string?>.Empty;
        }

        Microsoft.CodeAnalysis.Text.TextSpan span = amendableEventsArgument.Span;
        return ImmutableDictionary<string, string?>.Empty.Add(
            EventsArgumentSpanKey,
            $"{span.Start},{span.Length}");
    }

    /// <summary>
    /// Collects the driver variables whose subscriptions this body cannot see: those handed to other code,
    /// those whose session module is handed to other code, which can subscribe through it, and those handed to a
    /// consumer's module that may subscribe.
    /// </summary>
    /// <param name="body">The member body being analyzed.</param>
    /// <param name="semanticModel">The semantic model for the body.</param>
    /// <returns>The drivers that may be subscribed elsewhere.</returns>
    /// <remarks>
    /// Only the session module is followed. It is the module that subscribes, and every other module is handed to
    /// other code without giving that code any way to subscribe. A session module held in a local
    /// (<c>SessionModule session = driver.Session;</c>) escapes when that local does.
    /// </remarks>
    private static System.Collections.Generic.HashSet<ISymbol?> FindDriversThatMayBeSubscribedElsewhere(SyntaxNode body, SemanticModel semanticModel)
    {
        System.Collections.Generic.HashSet<ISymbol?> escapedVariables = DriverStartStateWalker.FindDriversWithUnknownStartedState(body, semanticModel);

        // The method that subscribes, handed on or kept rather than called: Prepare(driver.Session.SubscribeAsync). A
        // session module it is taken from may be a local's, whose declaration is judged below.
        foreach (MemberAccessExpressionSyntax methodGroup in AnalyzerSymbolHelpers.GetBodyDescendantNodes(body).OfType<MemberAccessExpressionSyntax>())
        {
            if (methodGroup.Name.Identifier.ValueText is "SubscribeAsync" or "ExecuteCommandAsync"
                && AnalyzerSymbolHelpers.PeelExpressionWrappers(methodGroup).Parent is not InvocationExpressionSyntax
                && AnalyzerSymbolHelpers.GetMemberChainRoot(methodGroup, out _) is { } holder)
            {
                escapedVariables.UnionWith(AnalyzerSymbolHelpers.GetNamedLocals([holder], semanticModel));
            }
        }

        foreach (SyntaxNode node in AnalyzerSymbolHelpers.GetBodyDescendantNodes(body))
        {
            if (node is ArgumentSyntax argument)
            {
                if (AnalyzerSymbolHelpers.Unwrap(argument.Expression) is IdentifierNameSyntax handedOn
                    && AnalyzerSymbolHelpers.IsModuleConstructionArgument(argument, semanticModel)
                    && AnalyzerSymbolHelpers.MaySubscribe(semanticModel.GetTypeInfo(argument.Parent!.Parent!).Type))
                {
                    escapedVariables.UnionWith(AnalyzerSymbolHelpers.GetNamedLocals([handedOn], semanticModel));
                }

                continue;
            }

            // A consumer's extension member may subscribe through the module: driver.Session.SubscribeToLogAsync(). The
            // receiver is asked for first: binding a method means binding the whole chain of calls before it.
            if (node is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax
                && AnalyzerSymbolHelpers.IsLibraryTypeNamed(semanticModel.GetTypeInfo(EventSubscriptionReader.GetReceiver((ExpressionSyntax)node)!).Type, "SessionModule")
                && DriverStartStateWalker.IsExtensionMember(semanticModel.GetSymbolInfo(node).Symbol)
                && AnalyzerSymbolHelpers.GetMemberChainRoot((ExpressionSyntax)node, out _) is { } root)
            {
                escapedVariables.UnionWith(AnalyzerSymbolHelpers.GetNamedLocals([root], semanticModel));
                continue;
            }

            // The read of the module: driver.Session, or driver.GetModule<SessionModule>("session").
            ExpressionSyntax? sessionMember = node switch
            {
                MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Session" } or MemberBindingExpressionSyntax { Name.Identifier.ValueText: "Session" } => (ExpressionSyntax)node,
                InvocationExpressionSyntax call when AnalyzerSymbolHelpers.GetInvokedName(call) is GenericNameSyntax { Identifier.ValueText: "GetModule" } => call,
                _ => null,
            };
            if (sessionMember is null
                || AnalyzerSymbolHelpers.GetMemberChainRoot(sessionMember, out int memberDepth) is not { } driverIdentifier
                || memberDepth != 1
                || !AnalyzerSymbolHelpers.IsLibraryTypeNamed(semanticModel.GetTypeInfo(sessionMember).Type, "SessionModule"))
            {
                continue;
            }

            // The expression whose value is the module is the whole conditional access when the read is its entire
            // non-null branch: driver?.Session.
            ExpressionSyntax sessionRead = sessionMember.Parent is ConditionalAccessExpressionSyntax conditionalAccess && conditionalAccess.WhenNotNull == sessionMember
                ? conditionalAccess
                : sessionMember;

            // The variables collected for drivers hold every other local handed on too, or given an extension method's call.
            bool sessionEscapes = AnalyzerSymbolHelpers.PeelExpressionWrappers(sessionRead).Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax alias }
                ? escapedVariables.Contains(semanticModel.GetDeclaredSymbol(alias))
                : AnalyzerSymbolHelpers.IsHandedToOtherCode(sessionRead);
            if (sessionEscapes)
            {
                escapedVariables.UnionWith(AnalyzerSymbolHelpers.GetNamedLocals([driverIdentifier], semanticModel));
            }
        }

        return escapedVariables;
    }

    /// <summary>
    /// Determines whether a driver expression names a driver this body creates and keeps to itself: a
    /// <c>new BiDiDriver(...)</c> in the event access itself, or a local initialized with one that is never handed
    /// to other code or given another driver. A consumer's own driver type that may subscribe itself does not count.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the body.</param>
    /// <param name="driverExpression">The expression the module is read from.</param>
    /// <param name="escapedVariables">The variables this body hands to other code.</param>
    /// <returns><see langword="true"/> if the body creates the driver and keeps it; otherwise <see langword="false"/>.</returns>
    private static bool IsDriverCreatedInBody(SemanticModel semanticModel, ExpressionSyntax driverExpression, System.Collections.Generic.HashSet<ISymbol?> escapedVariables)
    {
        return driverExpression switch
        {
            BaseObjectCreationExpressionSyntax creation => !MaySubscribeItself(semanticModel, creation),
            IdentifierNameSyntax identifier => semanticModel.GetSymbolInfo(identifier).Symbol is ILocalSymbol local
                && local.DeclaringSyntaxReferences[0].GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: BaseObjectCreationExpressionSyntax creation } declarator
                && !escapedVariables.Contains(local)
                && !MaySubscribeItself(semanticModel, creation)
                && !AnalyzerSymbolHelpers.GetLocalScope(declarator).MayRebind(local, semanticModel),
            _ => false,
        };
    }

    /// <summary>
    /// Determines whether a consumer's own driver type may subscribe without being asked to: it declares its
    /// own <c>StartAsync</c>, its source mentions a subscription, or a module it exposes may subscribe.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the body.</param>
    /// <param name="creation">The creation of the driver.</param>
    /// <returns><see langword="true"/> if the driver may subscribe itself; otherwise <see langword="false"/>.</returns>
    private static bool MaySubscribeItself(SemanticModel semanticModel, BaseObjectCreationExpressionSyntax creation)
    {
        ITypeSymbol? driverType = semanticModel.GetTypeInfo(creation).Type;
        return AnalyzerSymbolHelpers.MaySubscribe(driverType)
            || AnalyzerSymbolHelpers.GetConsumerTypes(driverType).Any(type => !type.GetMembers("StartAsync").IsEmpty
                || type.GetMembers().OfType<IPropertySymbol>().Any(property => property.Type is INamedTypeSymbol moduleType
                    && AnalyzerSymbolHelpers.IsModuleSubclass(moduleType)
                    && AnalyzerSymbolHelpers.MaySubscribe(moduleType)));
    }

    private static bool TryGetRemoteSubscriptions(
        SyntaxNodeAnalysisContext context,
        SyntaxNode node,
        out System.Collections.Generic.List<RemoteSubscription> remoteSubscriptions)
    {
        remoteSubscriptions = [];

        foreach (InvocationExpressionSyntax invocation in AnalyzerSymbolHelpers.GetBodyDescendantNodes(node).OfType<InvocationExpressionSyntax>())
        {
            if (EventSubscriptionReader.GetSubscriptionParameters(context, invocation) is not { } parameters)
            {
                continue;
            }

            // Extract event names from the SubscribeCommandParameters argument
            if (parameters is not BaseObjectCreationExpressionSyntax objectCreation)
            {
                // The subscription parameters are not created inline; they are held
                // in a variable (and possibly built up before the call), so the set
                // of subscribed event names cannot be determined from this call
                // site. Treat the whole set as unknowable so the caller suppresses
                // its warnings: a warning about missing code must prefer a false
                // negative over a false positive.
                return false;
            }

            System.Collections.Generic.HashSet<string> subscribedEvents = [];
            if (!EventSubscriptionReader.ExtractEventNamesFromSubscribeParameters(context, objectCreation, subscribedEvents))
            {
                // At least one subscribed event name could not be determined, so the
                // subscription set is incomplete. Reporting from an incomplete set would
                // warn about an event that is in fact subscribed.
                return false;
            }

            remoteSubscriptions.Add(new RemoteSubscription(GetSubscribingDriver(context.SemanticModel, invocation), subscribedEvents, GetAmendableEventsArgument(context, objectCreation)));
        }

        return true;
    }

    /// <summary>
    /// Gets the driver a subscription is sent through, when it is a local this body creates.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the body.</param>
    /// <param name="subscription">The <c>SubscribeAsync</c> or <c>ExecuteCommandAsync</c> call.</param>
    /// <returns>The local, or <see langword="null"/> when the call cannot be tied to one such driver.</returns>
    /// <remarks>
    /// A subscription sent through anything else (a session module held in a local, a driver that is another name for
    /// a created one) may be for any driver, and counts for all of them.
    /// </remarks>
    private static ISymbol? GetSubscribingDriver(SemanticModel semanticModel, InvocationExpressionSyntax subscription)
    {
        return AnalyzerSymbolHelpers.GetMemberChainRoot(subscription.Expression, out _) is { } root
            && semanticModel.GetSymbolInfo(root).Symbol is ILocalSymbol local
            && AnalyzerSymbolHelpers.IsCommandExecutorType(local.Type)
            && local.DeclaringSyntaxReferences[0].GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: BaseObjectCreationExpressionSyntax }
            ? local
            : null;
    }

    /// <summary>
    /// Gets the last events argument of a validated parameters construction, or <see langword="null"/> when
    /// the construction names its events somewhere the code fix cannot amend in place.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="objectCreation">The parameters construction, already read successfully.</param>
    /// <returns>The events argument, or <see langword="null"/>.</returns>
    private static ExpressionSyntax? GetAmendableEventsArgument(SyntaxNodeAnalysisContext context, BaseObjectCreationExpressionSyntax objectCreation)
    {
        // Its events were read, so a construction that passes arguments binds to a constructor.
        if (objectCreation.ArgumentList is not { Arguments.Count: > 0 } argumentList)
        {
            return null;
        }

        ExpressionSyntax lastArgument = AnalyzerSymbolHelpers.GetSubscribeEventsArguments(context.SemanticModel, objectCreation, argumentList)!.Last();

        // No argument can follow a single event name passed by name to the params parameter.
        bool isSingleAdditionalEvent = lastArgument.Parent is ArgumentSyntax { NameColon.Name.Identifier.ValueText: "additionalEventNames" }
            && context.SemanticModel.GetTypeInfo(lastArgument).Type?.SpecialType == SpecialType.System_String;
        return isSingleAdditionalEvent ? null : lastArgument;
    }

    /// <summary>
    /// A local subscription call, with the event it subscribes to and the method it calls.
    /// </summary>
    private sealed class SubscriptionCall
    {
        public SubscriptionCall(InvocationExpressionSyntax invocation, string eventName, string methodName, ISymbol? driver)
        {
            this.Invocation = invocation;
            this.EventName = eventName;
            this.MethodName = methodName;
            this.Driver = driver;
        }

        public InvocationExpressionSyntax Invocation { get; }

        public string EventName { get; }

        public string MethodName { get; }

        // Null for a driver constructed in the event access itself, which nothing else can name.
        public ISymbol? Driver { get; }
    }

    /// <summary>
    /// A subscription sent to the remote end, with the events it names.
    /// </summary>
    private sealed class RemoteSubscription
    {
        public RemoteSubscription(ISymbol? driver, System.Collections.Generic.HashSet<string> eventNames, ExpressionSyntax? amendableEventsArgument)
        {
            this.Driver = driver;
            this.EventNames = eventNames;
            this.AmendableEventsArgument = amendableEventsArgument;
        }

        // Null when the subscription cannot be tied to one driver this body creates.
        public ISymbol? Driver { get; }

        public System.Collections.Generic.HashSet<string> EventNames { get; }

        public ExpressionSyntax? AmendableEventsArgument { get; }
    }
}
