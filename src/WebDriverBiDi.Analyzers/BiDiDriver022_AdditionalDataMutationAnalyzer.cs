// <copyright file="BiDiDriver022_AdditionalDataMutationAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that warns when code writes values into one of the library's extension-data
/// dictionaries -- any property marked <c>[JsonExtensionData]</c>, which is
/// <c>AdditionalData</c> on a <see cref="WebDriverBiDi.CommandParameters"/> or other outbound
/// object, <c>CapabilityRequest.AdditionalCapabilities</c>, and
/// <c>Command.AdditionalCommandProperties</c> -- because <c>Dictionary&lt;string, object?&gt;</c>
/// values are serialized via reflection and are not compatible with native AOT or IL trimming.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver022_AdditionalDataMutationAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI022";

    private const string Category = "Reliability";

    private static readonly LocalizableString Title = "Extension data mutation is not AOT-safe";

    private static readonly LocalizableString MessageFormat = "Writing to '{0}.{1}' stores a value of a type that no serializer context is known to cover, so sending it may fail under native AOT or IL trimming. Name the type in a [JsonSerializable] attribute on a JsonSerializerContext in this project, and register that context with BiDiDriver.RegisterTypeInfoResolver.";

    private static readonly LocalizableString Description = "Values stored in one of the library's [JsonExtensionData] dictionaries are serialized by their runtime type, which under native AOT or trimming must have metadata from a registered context. The library's own context covers string, bool, int, long, uint, ulong, double, decimal, DateTime, List<object?>, Dictionary<string, object?> and the types its protocol types use, so a value of one of those types needs nothing. For any other type, name it in a [JsonSerializable] attribute on a JsonSerializerContext, and register that context with BiDiDriver.RegisterTypeInfoResolver before starting the driver.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi022");

    // Methods on Dictionary<TKey, TValue> that add new values (and therefore introduce
    // potentially non-AOT-safe objects that will be serialized later).
    private static readonly HashSet<string> ValueAddingMethodNames = new(StringComparer.Ordinal)
    {
        "Add",
        "TryAdd",
    };

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(compilationStart =>
        {
            // With reflection available, the serializer handles a value of any type.
            if (!SerializableTypeReader.IsReflectionUnavailable(compilationStart.Options))
            {
                return;
            }

            // A symbol absent from the compilation is null here, and then simply matches no attribute.
            Compilation compilation = compilationStart.Compilation;
            INamedTypeSymbol? extensionDataAttribute = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonExtensionDataAttribute");

            // Deferred, because only a write to one of the dictionaries ever asks for the types.
            Lazy<HashSet<ITypeSymbol>> coveredTypes = new(() => GetCoveredTypes(compilation));

            // Covers dict[key] = value and dict[key] ??= value.
            compilationStart.RegisterSyntaxNodeAction(nodeContext => AnalyzeAssignment(nodeContext, extensionDataAttribute, coveredTypes), SyntaxKind.SimpleAssignmentExpression, SyntaxKind.CoalesceAssignmentExpression);

            // Covers dict.Add(...) / dict.TryAdd(...) etc.
            compilationStart.RegisterSyntaxNodeAction(nodeContext => AnalyzeInvocation(nodeContext, extensionDataAttribute, coveredTypes), SyntaxKind.InvocationExpression);
        });
    }

    /// <summary>
    /// Gets the types that the library's own context, or a context the project declares, gives metadata for.
    /// </summary>
    /// <param name="compilation">The compilation, which references the library.</param>
    /// <returns>The types.</returns>
    private static HashSet<ITypeSymbol> GetCoveredTypes(Compilation compilation)
    {
        SerializableTypeReader reader = new(compilation);

        // The library's own types hold these in members internal to it, which are not imported from a referenced
        // assembly.
        INamedTypeSymbol stringType = compilation.GetSpecialType(SpecialType.System_String);
        INamedTypeSymbol jsonElementType = compilation.GetTypeByMetadataName("System.Text.Json.JsonElement")!;
        INamedTypeSymbol dictionaryType = compilation.GetTypeByMetadataName("System.Collections.Generic.Dictionary`2")!;
        List<ITypeSymbol> registeredTypes = [dictionaryType.Construct(stringType, stringType), dictionaryType.Construct(stringType, jsonElementType)];
        INamedTypeSymbol libraryContext = compilation.GetTypeByMetadataName("WebDriverBiDi.JsonConverters.WebDriverBiDiJsonSerializerContext")!;
        registeredTypes.AddRange(reader.GetRegisteredTypes(libraryContext));

        Stack<INamespaceOrTypeSymbol> pending = new([compilation.Assembly.GlobalNamespace]);
        while (pending.Count > 0)
        {
            foreach (INamespaceOrTypeSymbol member in pending.Pop().GetMembers().OfType<INamespaceOrTypeSymbol>())
            {
                pending.Push(member);
                if (member is INamedTypeSymbol type && reader.IsSerializerContext(type))
                {
                    registeredTypes.AddRange(reader.GetRegisteredTypes(type));
                }
            }
        }

        HashSet<ITypeSymbol> coveredTypes = reader.GetReachableTypes(
            registeredTypes,
            type => SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly)
                || SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, libraryContext.ContainingAssembly));

        // Likewise, for a list property that is optional or read-only, a library type serializes an internal List<T>.
        INamedTypeSymbol listType = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1")!;
        coveredTypes.UnionWith(coveredTypes
            .Where(type => SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, libraryContext.ContainingAssembly))
            .SelectMany(type => type.GetMembers().OfType<IPropertySymbol>())
            .Select(property => property.Type)
            .OfType<INamedTypeSymbol>()
            .Where(type => type.Name is "List" or "IList" or "IReadOnlyList")
            .Select(type => listType.Construct(type.TypeArguments[0]))
            .ToList());
        return coveredTypes;
    }

    private static IPropertySymbol? GetExtensionDataProperty(SyntaxNodeAnalysisContext context, ExpressionSyntax expression, INamedTypeSymbol? extensionDataAttribute)
    {
        // A property reference is written as a member access, a member binding, or a bare name once its
        // wrappers are peeled, and a member name cannot be aliased, so the written name settles the
        // question without a bind. Nearly every receiver in a file is rejected here, and anything that
        // is not one of those shapes cannot bind to a property either.
        // Only the wrappers a bind sees through are peeled: parentheses and the null-forgiving operator.
        // A cast is not peeled, because binding one yields a conversion rather than the property, so a
        // cast receiver is rejected here exactly as it was rejected by the bind before.
        ExpressionSyntax receiver = AnalyzerSymbolHelpers.UnwrapKeepingType(expression);

        if (receiver is not (MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or IdentifierNameSyntax)
            || !AnalyzerSymbolHelpers.ExtensionDataPropertyNames.Contains(receiver.GetLastToken().ValueText))
        {
            return null;
        }

        ISymbol? symbol = context.SemanticModel.GetSymbolInfo(expression).Symbol;
        if (symbol is not IPropertySymbol property)
        {
            return null;
        }

        // Require the declaring type to be a WebDriverBiDi type carrying [JsonExtensionData], so that a
        // user's own dictionary of the same shape and name is not matched, and so that every dictionary
        // the library serializes by reflection is -- not only the ones named AdditionalData.
        if (!AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(property.ContainingType)
            || !property.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, extensionDataAttribute)))
        {
            return null;
        }

        return property.Type is INamedTypeSymbol returnType && IsDictionaryStringObject(returnType) ? property : null;
    }

    private static bool IsDictionaryStringObject(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current != null; current = current.BaseType as INamedTypeSymbol)
        {
            if (current.OriginalDefinition.SpecialType == SpecialType.None
                && current.OriginalDefinition.Name == "Dictionary"
                && current.TypeArguments.Length == 2
                && current.TypeArguments[0].SpecialType == SpecialType.System_String
                && IsNullableObject(current.TypeArguments[1]))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNullableObject(ITypeSymbol typeArg)
    {
        // object? is represented as System.Object with NullableAnnotation.Annotated,
        // but in contexts where NullableAnnotation is not tracked it may be Oblivious.
        // Accept both; reject non-object types.
        return typeArg.SpecialType == SpecialType.System_Object;
    }

    // Returns the static type name of the receiver object (i.e. the thing before `.AdditionalData`), however the
    // access is wrapped: `cmd.AdditionalData`, `(cmd.AdditionalData)`, `cmd!.AdditionalData!` and `cmd?.AdditionalData`
    // all name the type of `cmd`.
    private static string ReceiverTypeName(SyntaxNodeAnalysisContext context, ExpressionSyntax additionalDataExpr)
    {
        if (EventSubscriptionReader.GetReceiver(AnalyzerSymbolHelpers.UnwrapKeepingType(additionalDataExpr)) is { } receiver)
        {
            return context.SemanticModel.GetTypeInfo(receiver).Type!.Name;
        }

        // An unqualified access (`AdditionalData[key]` inside the declaring type or one derived from it) has no
        // receiver to name. Every caller has already run GetExtensionDataProperty on this expression, so it binds
        // to a property symbol here.
        IPropertySymbol property = (IPropertySymbol)context.SemanticModel.GetSymbolInfo(additionalDataExpr).Symbol!;
        return property.ContainingType.Name;
    }

    private static void AnalyzeAssignment(SyntaxNodeAnalysisContext context, INamedTypeSymbol? extensionDataAttribute, Lazy<HashSet<ITypeSymbol>> coveredTypes)
    {
        AssignmentExpressionSyntax assignment = (AssignmentExpressionSyntax)context.Node;

        // The statement form: someExpr.AdditionalData[key] = value
        if (AnalyzerSymbolHelpers.Unwrap(assignment.Left) is ElementAccessExpressionSyntax elementAccess)
        {
            if (GetExtensionDataProperty(context, elementAccess.Expression, extensionDataAttribute) is { } indexedProperty
                && NeedsRegistration(context, assignment.Right, coveredTypes))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, assignment.GetLocation(), ReceiverTypeName(context, elementAccess.Expression), indexedProperty.Name));
            }

            return;
        }

        // The two nested-initializer spellings inside an object initializer, which write into the
        // get-only property's dictionary rather than assigning the property:
        //   new P { AdditionalData = { ["key"] = value } }   (an indexer element)
        //   new P { AdditionalData = { { "key", value } } }  (a collection element)
        // Both arrive here as the outer `AdditionalData = { ... }` assignment. Each element is
        // reported on its own, as the equivalent statement-form writes would be; the indexer
        // elements are themselves assignments, but their left side is an implicit element access
        // rather than an element access, so they fall through the test above without a report.
        if (assignment.Left is IdentifierNameSyntax
            && assignment.Right is InitializerExpressionSyntax elements
            && GetExtensionDataProperty(context, assignment.Left, extensionDataAttribute) is { } initializedProperty)
        {
            // An assignment whose value is an initializer only parses inside an object initializer.
            string typeName = InitializedTypeName(context, (InitializerExpressionSyntax)assignment.Parent!);
            foreach (ExpressionSyntax element in elements.Expressions)
            {
                ExpressionSyntax? value = element switch
                {
                    AssignmentExpressionSyntax indexerElement => indexerElement.Right,
                    InitializerExpressionSyntax { Expressions.Count: > 1 } pair => pair.Expressions[1],
                    _ => null,
                };

                if (NeedsRegistration(context, value, coveredTypes))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rule, element.GetLocation(), typeName, initializedProperty.Name));
                }
            }
        }
    }

    // Returns the name of the type an object initializer initializes: the created type for
    // `new P { ... }`, or the member's type for a nested `Member = { ... }` initializer. An object
    // initializer has one of those two parents, and both bind to a type here: the AdditionalData
    // property inside it has already resolved to a library property, so the initialized type is a
    // library type.
    private static string InitializedTypeName(SyntaxNodeAnalysisContext context, InitializerExpressionSyntax objectInitializer)
    {
        ExpressionSyntax initialized = objectInitializer.Parent is BaseObjectCreationExpressionSyntax creation
            ? creation
            : ((AssignmentExpressionSyntax)objectInitializer.Parent!).Left;
        return context.SemanticModel.GetTypeInfo(initialized).Type!.Name;
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context, INamedTypeSymbol? extensionDataAttribute, Lazy<HashSet<ITypeSymbol>> coveredTypes)
    {
        InvocationExpressionSyntax invocation = (InvocationExpressionSyntax)context.Node;

        // The call may be made through a conditional access: cmd.AdditionalData?.Add("key", value).
        if (EventSubscriptionReader.GetReceiver(invocation.Expression) is not { } dictionary
            || !ValueAddingMethodNames.Contains(AnalyzerSymbolHelpers.GetInvokedMethodName(invocation)))
        {
            return;
        }

        if (GetExtensionDataProperty(context, dictionary, extensionDataAttribute) is not { } property)
        {
            return;
        }

        // The dictionary's Add and TryAdd take the key, then the value. A call that does not bind, or binds to a
        // consumer's own extension method with no such parameter, yields no value to judge.
        ExpressionSyntax? value = context.SemanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol method
            ? AnalyzerSymbolHelpers.GetArgumentForParameter(invocation, method, "value")?.Expression
            : null;
        if (!NeedsRegistration(context, value, coveredTypes))
        {
            return;
        }

        string typeName = ReceiverTypeName(context, dictionary);
        context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), typeName, property.Name));
    }

    /// <summary>
    /// Determines whether a value written to an extension-data dictionary may have a runtime type that no known
    /// context covers.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="value">The value written, or <see langword="null"/> when the write's value cannot be read.</param>
    /// <param name="coveredTypes">The types that the library's context and the project's own give metadata for.</param>
    /// <returns><see langword="true"/> unless the value is null or its compile-time type is a covered one.</returns>
    /// <remarks>
    /// A value typed <see cref="object"/> may hold anything at run time, so it is still reported, unless the expression
    /// shows what it holds: each value a conditional or <c>switch</c> expression chooses from, or the operand of a cast.
    /// </remarks>
    private static bool NeedsRegistration(SyntaxNodeAnalysisContext context, ExpressionSyntax? value, Lazy<HashSet<ITypeSymbol>> coveredTypes)
    {
        if (value is null)
        {
            return true;
        }

        // null, null!, (object?)null and default alike.
        if (context.SemanticModel.GetConstantValue(AnalyzerSymbolHelpers.Unwrap(value)) is { HasValue: true, Value: null })
        {
            return false;
        }

        // An expression that has no type of its own takes that of the dictionary's values.
        ITypeSymbol? type = context.SemanticModel.GetTypeInfo(value).Type;
        if (type is null or { SpecialType: SpecialType.System_Object })
        {
            ExpressionSyntax written = AnalyzerSymbolHelpers.Unwrap(value);
            return written switch
            {
                ConditionalExpressionSyntax conditional => NeedsRegistration(context, conditional.WhenTrue, coveredTypes) || NeedsRegistration(context, conditional.WhenFalse, coveredTypes),
                SwitchExpressionSyntax switchExpression => switchExpression.Arms.Any(arm => NeedsRegistration(context, arm.Expression, coveredTypes)),
                ThrowExpressionSyntax => false,
                _ => written == value || NeedsRegistration(context, written, coveredTypes),
            };
        }

        if (type is INamedTypeSymbol nullable && nullable.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            type = nullable.TypeArguments[0];
        }

        return !coveredTypes.Value.Contains(type);
    }
}
