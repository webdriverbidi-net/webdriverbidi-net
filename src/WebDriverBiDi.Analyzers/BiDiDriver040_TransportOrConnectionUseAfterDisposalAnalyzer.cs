// <copyright file="BiDiDriver040_TransportOrConnectionUseAfterDisposalAnalyzer.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Analyzer that detects a <c>Transport</c> or a <c>Connection</c> being used after it has been disposed.
/// </summary>
/// <remarks>
/// Disposal is terminal for both: each marks itself disposed before tearing anything down, and cannot be
/// started or connected again. This is the companion of BIDI029, which says the same of a <c>BiDiDriver</c>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver040_TransportOrConnectionUseAfterDisposalAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI040";

    private const string Category = "Usage";

    private const string TransportTypeName = "Transport";

    private const string ConnectionTypeName = "Connection";

    /// <summary>
    /// The members of <c>Transport</c> that throw <see cref="System.ObjectDisposedException"/> once it is disposed.
    /// <c>DisconnectAsync</c> finds a disposed transport disconnected and returns, and <c>CancelCommand</c> and
    /// <c>RegisterEventMessage</c> do not check, so none of them is reported.
    /// </summary>
    private static readonly HashSet<string> DisposalGuardedTransportMethods =
    [
        "ConnectAsync",
        "SendCommandAsync",
        "RegisterTypeInfoResolverAsync",
    ];

    /// <summary>
    /// The members of <c>Connection</c> that throw once it is disposed: <c>StartAsync</c> throws
    /// <see cref="System.ObjectDisposedException"/>, and <c>SendDataAsync</c> finds the connection inactive. A
    /// disposed connection's <c>StopAsync</c> does nothing, so it is not reported.
    /// </summary>
    private static readonly HashSet<string> DisposalGuardedConnectionMethods =
    [
        "StartAsync",
        "SendDataAsync",
    ];

    private static readonly LocalizableString Title = "Transport or connection used after disposal";

    private static readonly LocalizableString MessageFormat = "'{0}' is called on '{1}' after it has been disposed. A disposed {2} cannot be reused; create a new one instead.";

    private static readonly LocalizableString Description = "A Transport or a Connection marks itself disposed before releasing anything, and from then on a Transport's ConnectAsync, SendCommandAsync and RegisterTypeInfoResolverAsync, and a Connection's StartAsync and SendDataAsync, throw. Disposal is terminal, so code that needs a connection after disposing must construct a new one.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi040");

    private static readonly DisposalRules TransportAndConnectionRules = new(
        IsTransportOrConnectionType,
        GetVariableName,
        ["DisposeAsync"],
        ThrowsAfterDisposal);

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
        DisposalStateWalker.Walk(
            context,
            TransportAndConnectionRules,
            (invocation, method, variableName) =>
                context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), method.Name, variableName, method.ContainingType.Name)));
    }

    private static bool IsTransportOrConnectionType(ITypeSymbol? type)
    {
        return AnalyzerSymbolHelpers.HasTypeOrBaseOrInterface(type, TransportTypeName, ConnectionTypeName);
    }

    /// <summary>
    /// Names the transport or connection an invocation is made on.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <param name="body">The member body being walked.</param>
    /// <param name="semanticModel">The semantic model for the member.</param>
    /// <param name="isDirectCall">Whether the call is made on the variable itself.</param>
    /// <returns>The variable's name, or <see langword="null"/>.</returns>
    /// <remarks>
    /// Both types guard only their own members, so nothing but a call on the variable itself is judged. The
    /// receiver may still be wrapped: <c>transport!.ConnectAsync(url)</c>.
    /// </remarks>
    private static string? GetVariableName(InvocationExpressionSyntax invocation, SyntaxNode body, SemanticModel semanticModel, out bool isDirectCall)
    {
        isDirectCall = false;

        IdentifierNameSyntax? receiver = AnalyzerSymbolHelpers.GetMemberChainRoot(invocation.Expression, out int memberDepth);
        if (receiver is null || memberDepth != 1)
        {
            return null;
        }

        // State is keyed by name, so a field or a range variable sharing a tracked local's name is not that local.
        if (semanticModel.GetSymbolInfo(receiver).Symbol is not ILocalSymbol local || !IsTransportOrConnectionType(local.Type))
        {
            return null;
        }

        isDirectCall = true;
        return receiver.Identifier.ValueText;
    }

    /// <summary>
    /// Determines whether a method throws once its transport or connection is disposed.
    /// </summary>
    /// <param name="method">The resolved method.</param>
    /// <returns><see langword="true"/> if the method is one of the library's own guarded members; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Only a call that binds to the library's declaration is judged. An override on a derived type need not call
    /// the base member, so whether it throws is unknown.
    /// </remarks>
    private static bool ThrowsAfterDisposal(IMethodSymbol method)
    {
        return (AnalyzerSymbolHelpers.IsLibraryTypeNamed(method.ContainingType, TransportTypeName) && DisposalGuardedTransportMethods.Contains(method.Name))
            || (AnalyzerSymbolHelpers.IsLibraryTypeNamed(method.ContainingType, ConnectionTypeName) && DisposalGuardedConnectionMethods.Contains(method.Name));
    }
}
