// <copyright file="BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects the use of parameterless constructor for CommandParameters classes
/// that have a public static Reset property, when no properties are set after construction.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver014_ParameterlessConstructorWithResetPropertyAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI014";

    /// <summary>
    /// The key of the diagnostic property that carries the fully qualified name of the type declaring
    /// the reset property, for the code fix to write the replacement's receiver from.
    /// </summary>
    public const string DeclaringTypeFullNamePropertyName = "DeclaringTypeFullName";

    private const string Category = "Usage";

    private static readonly LocalizableString Title = "Use Reset property instead of parameterless constructor";

    private static readonly LocalizableString MessageFormat = "Use '{0}.{1}' instead of 'new {0}()' to make the intent of resetting more explicit. The parameterless constructor should only be used when setting properties afterward.";

    private static readonly LocalizableString Description = "CommandParameters classes with Reset properties should use the Reset property instead of the parameterless constructor to make the intent clear. The parameterless constructor should only be used when properties will be set after construction.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi014");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        // Register for method body analysis
        context.RegisterSyntaxNodeAction(AnalyzeMethodBody, AnalyzerSymbolHelpers.ExecutableBodyKinds);
    }

    private static void AnalyzeMethodBody(SyntaxNodeAnalysisContext context)
    {
        SemanticModel semanticModel = context.SemanticModel;

        // Track variables created with parameterless constructor and whether properties are set
        List<VariableState> trackedVariables = [];

        // Walk through all statements in the method, constructor, or top-level program.
        foreach (StatementSyntax statement in AnalyzerSymbolHelpers.GetAllStatements(context.Node))
        {
            // Check for variable declaration: var params = new CommandParameters()
            if (statement is LocalDeclarationStatementSyntax localDecl)
            {
                AnalyzeLocalDeclaration(localDecl, context, semanticModel, trackedVariables);
            }
        }

        // Both walks below only ever mark a variable that is already tracked, so a member that declares
        // no parameters object -- nearly every member in a consumer's codebase -- skips them entirely.
        if (trackedVariables.Count > 0)
        {
            MarkVariablesConfiguredThroughMembers(context.Node, semanticModel, trackedVariables);

            // A tracked object handed to a method outside the library may be configured by that method
            // (Configure(parameters) before the command is sent), which this rule cannot see; the
            // Warning severity prefers a missed report to accusing code that does configure the object.
            // Passing it to a library method — the command that sends it — is not configuration.
            MarkVariablesPassedOutsideLibrary(context.Node, semanticModel, trackedVariables);

            // A tracked object handed on in any other way — returned to the caller, stored in a field, placed in a
            // collection, or used to initialize another variable — may likewise be configured by code this rule
            // cannot see: a factory method returning a bare parameters object for its caller to fill in, say.
            // Arguments were judged above, callee by callee, so they are left out here.
            HashSet<ISymbol?> handedOnVariables = AnalyzerSymbolHelpers.FindVariablesHandedToOtherCode(context.Node, semanticModel, includeArguments: false);
            foreach (VariableState state in trackedVariables)
            {
                state.HasPropertyAssignment |= handedOnVariables.Contains(state.Variable);
            }
        }

        // Report diagnostics for variables that were never assigned properties
        foreach (VariableState state in trackedVariables)
        {
            if (!state.HasPropertyAssignment && state.ResetPropertyName != null)
            {
                Diagnostic diagnostic = Diagnostic.Create(
                    Rule,
                    state.ConstructorLocation,
                    CreateDiagnosticProperties(state.TypeName, state.ResetPropertyName, state.DeclaringTypeName, state.DeclaringTypeFullName),
                    state.TypeName,
                    state.ResetPropertyName);

                context.ReportDiagnostic(diagnostic);
            }
        }

        // Also detect inline constructor usage in method call arguments, e.g.:
        //   await driver.Emulation.SetTimeZoneOverrideAsync(new SetTimeZoneOverrideCommandParameters())
        // An inline constructor has no variable to assign properties to afterward, so any
        // parameterless constructor with a Reset property used inline is always a diagnostic.
        AnalyzeInlineConstructors(context.Node, context, semanticModel);
    }

    private static void AnalyzeInlineConstructors(
        SyntaxNode node,
        SyntaxNodeAnalysisContext context,
        SemanticModel semanticModel)
    {
        foreach (ArgumentSyntax argument in AnalyzerSymbolHelpers.GetBodyDescendantNodes(node).OfType<ArgumentSyntax>())
        {
            // BaseObjectCreationExpressionSyntax, not ObjectCreationExpressionSyntax, so that the
            // target-typed form (`new()`) is recognized; it is the library's own reset idiom.
            if (AnalyzerSymbolHelpers.Unwrap(argument.Expression) is not BaseObjectCreationExpressionSyntax objectCreation)
            {
                continue;
            }

            // Parameterless?
            if (objectCreation.ArgumentList != null && objectCreation.ArgumentList.Arguments.Count > 0)
            {
                continue;
            }

            // Has object initializer with properties set? Then intent is clear — suppress.
            if (objectCreation.Initializer != null && objectCreation.Initializer.Expressions.Count > 0)
            {
                continue;
            }

            ITypeSymbol type = semanticModel.GetTypeInfo(objectCreation).Type!;
            if (!IsCommandParametersType(type))
            {
                continue;
            }

            ResetPropertyInfo? resetProperty = GetResetProperty(type);
            if (resetProperty == null)
            {
                continue;
            }

            // The object reaches the diagnostic unconfigured only if nothing between here and the
            // command can configure it, which is the same test the variable form applies in
            // MarkVariablesPassedOutsideLibrary. A callee the analyzer cannot resolve, one declared
            // outside the library, or an indexer (whose symbol is a property, not a method) may all
            // set properties on the object before it is used.
            IMethodSymbol? callee = semanticModel.GetSymbolInfo(argument.Parent!.Parent!).Symbol as IMethodSymbol;
            if (callee is null || !AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(callee.ContainingType))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                objectCreation.GetLocation(),
                CreateDiagnosticProperties(type.Name, resetProperty.PropertyName, resetProperty.DeclaringTypeName, resetProperty.DeclaringTypeFullName),
                type.Name,
                resetProperty.PropertyName));
        }
    }

    private static void MarkVariablesPassedOutsideLibrary(
        SyntaxNode node,
        SemanticModel semanticModel,
        List<VariableState> trackedVariables)
    {
        foreach (IdentifierNameSyntax identifier in AnalyzerSymbolHelpers.GetBodyDescendantNodes(node).OfType<IdentifierNameSyntax>())
        {
            // The object may be passed under a wrapper: Configure(parameters!), Configure((parameters, 1)). An
            // indexer argument (dictionary[parameters]) has a bracketed argument list and hands the object to
            // nothing that could configure it.
            if (GetTrackedState(identifier, semanticModel, trackedVariables) is not { } state
                || AnalyzerSymbolHelpers.PeelValueWrappers(identifier, out _).Parent is not ArgumentSyntax { Parent: ArgumentListSyntax argumentList })
            {
                continue;
            }

            // An unresolved callee, or one declared outside the library, may configure the object.
            IMethodSymbol? callee = semanticModel.GetSymbolInfo(argumentList.Parent!).Symbol as IMethodSymbol;
            if (callee is null || !AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(callee.ContainingType))
            {
                state.HasPropertyAssignment = true;
            }
        }
    }

    private static VariableState? GetTrackedState(IdentifierNameSyntax identifier, SemanticModel semanticModel, List<VariableState> trackedVariables)
    {
        // The names are compared first because binding costs far more.
        return trackedVariables.FirstOrDefault(state => state.Name == identifier.Identifier.ValueText
            && SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(identifier).Symbol, state.Variable));
    }

    private static ImmutableDictionary<string, string?> CreateDiagnosticProperties(string typeName, string resetPropertyName, string declaringTypeName, string declaringTypeFullName)
    {
        ImmutableDictionary<string, string?>.Builder properties = ImmutableDictionary.CreateBuilder<string, string?>();
        properties.Add("TypeName", typeName);
        properties.Add("ResetPropertyName", resetPropertyName);
        properties.Add("DeclaringTypeName", declaringTypeName);
        properties.Add(DeclaringTypeFullNamePropertyName, declaringTypeFullName);
        return properties.ToImmutable();
    }

    private static void AnalyzeLocalDeclaration(
        LocalDeclarationStatementSyntax localDecl,
        SyntaxNodeAnalysisContext context,
        SemanticModel semanticModel,
        List<VariableState> trackedVariables)
    {
        foreach (VariableDeclaratorSyntax variable in localDecl.Declaration.Variables)
        {
            // BaseObjectCreationExpressionSyntax so the target-typed form (`new()`) is recognized.
            if (variable.Initializer is null || AnalyzerSymbolHelpers.Unwrap(variable.Initializer.Value) is not BaseObjectCreationExpressionSyntax objectCreation)
            {
                continue;
            }

            // Check if it's a parameterless constructor call
            if (objectCreation.ArgumentList != null && objectCreation.ArgumentList.Arguments.Count > 0)
            {
                continue;
            }

            ITypeSymbol type = semanticModel.GetTypeInfo(objectCreation).Type!;

            // Check if this is a CommandParameters type
            if (!IsCommandParametersType(type))
            {
                continue;
            }

            // Check if the type (or one of its base types) has a public static Reset property
            ResetPropertyInfo? resetProperty = GetResetProperty(type);
            if (resetProperty == null)
            {
                continue;
            }

            // Check if object initializer is present: new Type() { Property = value }
            bool hasObjectInitializer = objectCreation.Initializer != null && objectCreation.Initializer.Expressions.Count > 0;

            // Track this variable
            trackedVariables.Add(new VariableState
            {
                Variable = semanticModel.GetDeclaredSymbol(variable),
                Name = variable.Identifier.ValueText,
                TypeName = type.Name,
                ResetPropertyName = resetProperty.PropertyName,
                DeclaringTypeName = resetProperty.DeclaringTypeName,
                DeclaringTypeFullName = resetProperty.DeclaringTypeFullName,
                ConstructorLocation = objectCreation.GetLocation(),
                HasPropertyAssignment = hasObjectInitializer,
            });
        }
    }

    /// <summary>
    /// Marks every tracked variable that the body configures through one of its members: a method called through it
    /// (<c>parameters.BrowsingContextIds.Add(id)</c>, in a lambda too), an assignment to a member (<c>parameters.TimeZone = "UTC"</c>,
    /// also as a deconstruction target or inside a larger expression), or a member handed on
    /// (<c>Fill(parameters.BrowsingContextIds)</c>, <c>ids.ForEach(parameters.BrowsingContextIds.Add)</c>).
    /// </summary>
    /// <param name="body">The member body.</param>
    /// <param name="semanticModel">The semantic model for the body.</param>
    /// <param name="trackedVariables">The tracked variables.</param>
    private static void MarkVariablesConfiguredThroughMembers(SyntaxNode body, SemanticModel semanticModel, List<VariableState> trackedVariables)
    {
        foreach (IdentifierNameSyntax mention in AnalyzerSymbolHelpers.GetBodyDescendantNodes(body).OfType<IdentifierNameSyntax>())
        {
            if (GetTrackedState(mention, semanticModel, trackedVariables) is not { HasPropertyAssignment: false } state)
            {
                continue;
            }

            // Under another name, or through a conditional access, the object is configured out of this walk's sight.
            if (IsAliasedOrConfiguredConditionally(AnalyzerSymbolHelpers.PeelExpressionWrappers(mention)))
            {
                state.HasPropertyAssignment = true;
                continue;
            }

            // The chain is read through the wrappers it may carry: parameters!.TimeZone, parameters.BrowsingContextIds!.Add(id),
            // (flag ? parameters : other).TimeZone.
            ExpressionSyntax chainTop = mention;
            ExpressionSyntax? receiver = null;
            while (true)
            {
                SyntaxNode parent = chainTop.Parent!;
                bool readsMember = (parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Expression == chainTop)
                    || (parent is ElementAccessExpressionSyntax elementAccess && elementAccess.Expression == chainTop);
                if (!readsMember && parent is not (ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax or ConditionalExpressionSyntax or CastExpressionSyntax))
                {
                    break;
                }

                if (readsMember)
                {
                    receiver ??= chainTop;
                }

                chainTop = (ExpressionSyntax)parent;
            }

            if (receiver is not null && IsConfiguringUse(chainTop, receiver, semanticModel))
            {
                state.HasPropertyAssignment = true;
            }
        }
    }

    private static bool IsAliasedOrConfiguredConditionally(SyntaxNode mention)
    {
        switch (mention.Parent)
        {
            // ref var alias = ref parameters;
            case RefExpressionSyntax:
                return true;

            // parameters is { } alias
            case IsPatternExpressionSyntax patternMatch:
                return patternMatch.Pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Any();

            // parameters?.TimeZone = "UTC", parameters?.BrowsingContextIds.Add(id); parameters?.TimeZone alone only reads.
            case ConditionalAccessExpressionSyntax conditionalAccess:
                ExpressionSyntax whenNotNull = conditionalAccess.WhenNotNull;
                while (whenNotNull is ConditionalAccessExpressionSyntax nested)
                {
                    whenNotNull = nested.WhenNotNull;
                }

                return whenNotNull is AssignmentExpressionSyntax or InvocationExpressionSyntax;
            default:
                return false;
        }
    }

    private static bool IsConfiguringUse(ExpressionSyntax chainTop, ExpressionSyntax mention, SemanticModel semanticModel)
    {
        if (chainTop.Parent is InvocationExpressionSyntax invocation && invocation.Expression == chainTop)
        {
            return true;
        }

        if (IsAssignmentTarget(chainTop))
        {
            // A member of the object itself must be a property; a field is not part of what is sent.
            return chainTop is not MemberAccessExpressionSyntax { Expression: var receiver } memberAccess
                || receiver != mention
                || semanticModel.GetSymbolInfo(memberAccess).Symbol is IPropertySymbol;
        }

        // A member handed on can be filled in by whatever receives it, unless it is a value or a string. A method group
        // has no type.
        if (!AnalyzerSymbolHelpers.IsHandedToOtherCode(chainTop))
        {
            return false;
        }

        ITypeSymbol? memberType = semanticModel.GetTypeInfo(chainTop).Type;
        return memberType is null || !(memberType.IsValueType || memberType.SpecialType == SpecialType.System_String);
    }

    private static bool IsAssignmentTarget(ExpressionSyntax expression)
    {
        // The left of an assignment, or an element of a deconstruction there: (parameters.TimeZone, _) = ("UTC", 0).
        SyntaxNode current = expression;
        while (current.Parent is ArgumentSyntax { Parent: TupleExpressionSyntax tuple })
        {
            current = tuple;
        }

        return current.Parent is AssignmentExpressionSyntax assignment && assignment.Left == current;
    }

    private static bool IsCommandParametersType(ITypeSymbol type)
    {
        // Check if the type inherits from CommandParameters or CommandParameters<T>
        INamedTypeSymbol? baseType = type.BaseType;
        while (baseType != null)
        {
            if (baseType.Name == "CommandParameters" && baseType.ContainingNamespace!.ToString() == "WebDriverBiDi")
            {
                return true;
            }

            baseType = baseType.BaseType;
        }

        return false;
    }

    private static ResetPropertyInfo? GetResetProperty(ITypeSymbol type)
    {
        // Look for a public static property that starts with "Reset" and returns the constructed type itself, so that
        // it can stand in for the constructor call wherever that is written. The property may be declared on the
        // constructed type or inherited from a base class; ITypeSymbol.GetMembers() returns declared members only, so
        // the base-type chain is walked explicitly. A reset helper declared on an abstract base that returns the
        // derived type (SetGeolocationOverrideCommandParameters.ResetGeolocationOverride, used with the derived
        // SetGeolocationOverrideCoordinatesCommandParameters) is therefore recognized. One that returns a base of the
        // constructed type is not: a consumer's subclass is a different object from what its base's reset property
        // returns. Property-level sentinels that return an unrelated type (Viewport, double) are not either.
        for (ITypeSymbol? current = type; current != null; current = current.BaseType)
        {
            IEnumerable<IPropertySymbol> properties = current.GetMembers()
                .OfType<IPropertySymbol>()
                .Where(p => p.IsStatic && p.DeclaredAccessibility == Accessibility.Public);

            foreach (IPropertySymbol property in properties)
            {
                if (property.Name.StartsWith("Reset", System.StringComparison.Ordinal) && SymbolEqualityComparer.Default.Equals(property.Type, type))
                {
                    return new ResetPropertyInfo(property.Name, current.Name, current.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                }
            }
        }

        return null;
    }

    private class VariableState
    {
        public ISymbol? Variable { get; set; }

        public string Name { get; set; } = string.Empty;

        public string TypeName { get; set; } = string.Empty;

        public string? ResetPropertyName { get; set; }

        public string DeclaringTypeName { get; set; } = string.Empty;

        public string DeclaringTypeFullName { get; set; } = string.Empty;

        public Location ConstructorLocation { get; set; } = Location.None;

        public bool HasPropertyAssignment { get; set; }
    }

    private class ResetPropertyInfo
    {
        public ResetPropertyInfo(string propertyName, string declaringTypeName, string declaringTypeFullName)
        {
            this.PropertyName = propertyName;
            this.DeclaringTypeName = declaringTypeName;
            this.DeclaringTypeFullName = declaringTypeFullName;
        }

        public string PropertyName { get; }

        public string DeclaringTypeName { get; }

        /// <summary>
        /// Gets the fully qualified name of the declaring type. The code fix writes the reset
        /// property's receiver from this and lets the simplifier shorten it, so the replacement
        /// resolves whether or not the declaring type's namespace is imported at the fix site.
        /// </summary>
        public string DeclaringTypeFullName { get; }
    }
}
