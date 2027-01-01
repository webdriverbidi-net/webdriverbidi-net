// <copyright file="BiDiDriver024_DuplicateStartAsyncAnalyzer.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Analyzer that detects a second <c>StartAsync</c> call on a <c>BiDiDriver</c>, whether or not it has been stopped in
/// between. A driver serves one session, so the call throws a <c>WebDriverBiDiConnectionException</c> at runtime.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver024_DuplicateStartAsyncAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI024";

    private const string Category = "Usage";

    private static readonly LocalizableString Title = "StartAsync called again on the same BiDiDriver";

    private static readonly LocalizableString MessageFormat = "StartAsync() has already been called on this BiDiDriver. A driver serves one session, so calling StartAsync() again throws, even after StopAsync(). Create a new driver to connect again.";

    private static readonly LocalizableString Description = "A BiDiDriver serves one session. Calling StartAsync() once the driver has connected throws a WebDriverBiDiConnectionException, whether the session is in progress or has ended. To connect again, create a new driver. A StartAsync() that failed can be tried again.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi024");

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
        // Only a call to StartAsync is ever reported, and the walk binds every declaration it sees.
        if (!AnalyzerSymbolHelpers.ContainsIdentifier(context.Node, "StartAsync"))
        {
            return;
        }

        // The walker reports each StartAsync with the state before the call takes effect, so a
        // StartAsync that finds the driver already started on every path is the duplicate.
        DriverStartStateWalker.Walk(context, AnalyzerSymbolHelpers.IsCommandExecutorType, (invocation, method, driverVariableName, isStarted, isDirectDriverCall) =>
        {
            // The call must be on the driver itself: a module reached through the driver may declare
            // a command of the same name, and calling that is not a second start of the driver.
            if (method.Name == "StartAsync" && isStarted && isDirectDriverCall
                && AnalyzerSymbolHelpers.IsCommandExecutorType(method.ContainingType))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation()));
            }
        });
    }
}
