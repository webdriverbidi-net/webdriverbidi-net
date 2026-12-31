// <copyright file="BiDiDriver033_ExtensionDataShadowsPropertyAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects an entry with a constant name, written to one of the library's extension-data dictionaries
/// (<c>AdditionalData</c>, <c>AdditionalCapabilities</c>, <c>Command.AdditionalCommandProperties</c>), that reuses
/// the name of a property the same object already serializes. The object would carry that name twice, and sending
/// it throws a <c>WebDriverBiDiSerializationException</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver033_ExtensionDataShadowsPropertyAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI033";

    private const string Category = "Usage";

    // JsonIgnoreCondition.Always, which is also what [JsonIgnore] means when no condition is named.
    private const int JsonIgnoreConditionAlways = 1;

    private const int JsonIgnoreConditionWhenWriting = 4;

    private static readonly LocalizableString Title = "Extension data entry reuses a serialized property name";

    private static readonly LocalizableString MessageFormat = "'{0}' is a property name that {1} already serializes, so sending it throws a WebDriverBiDiSerializationException instead of writing the name twice. Set the typed property instead, or give the entry a different name.";

    private static readonly LocalizableString Description = "The library's extension-data dictionaries add properties to the JSON object their owner writes. An entry named for a property the object already writes would put that name in the object twice, which has no defined meaning, so the library throws a WebDriverBiDiSerializationException when the object is sent. Set the typed property to send that value; use the dictionary only for names the type does not already write.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi033");

    private static readonly string[] EntryAddingMethodNames = ["Add", "TryAdd"];

    // The names a library Command writes: its id, method and params.
    private static readonly string[] CommandPropertyNames = ["id", "method", "params"];

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(compilationStart =>
        {
            // A symbol that is absent from the compilation is null here, and then simply matches no attribute.
            JsonAttributes attributes = new(
                compilationStart.Compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonExtensionDataAttribute"),
                compilationStart.Compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIgnoreAttribute"),
                compilationStart.Compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIncludeAttribute"),
                compilationStart.Compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonPropertyNameAttribute"));

            compilationStart.RegisterSyntaxNodeAction(nodeContext => AnalyzeAssignment(nodeContext, attributes), SyntaxKind.SimpleAssignmentExpression);
            compilationStart.RegisterSyntaxNodeAction(nodeContext => AnalyzeInvocation(nodeContext, attributes), SyntaxKind.InvocationExpression);
        });
    }

    private static void AnalyzeAssignment(SyntaxNodeAnalysisContext context, JsonAttributes attributes)
    {
        AssignmentExpressionSyntax assignment = (AssignmentExpressionSyntax)context.Node;

        // The statement form: owner.AdditionalData["name"] = value;
        if (AnalyzerSymbolHelpers.Unwrap(assignment.Left) is ElementAccessExpressionSyntax { ArgumentList.Arguments: { Count: > 0 } indexArguments } elementAccess)
        {
            if (GetExtensionDataOwnerType(context.SemanticModel, elementAccess.Expression, attributes) is { } indexedOwnerType)
            {
                ReportIfShadowing(context, indexArguments[0].Expression, indexedOwnerType, attributes);
            }

            return;
        }

        // The nested-initializer forms, which write into the get-only dictionary rather than assigning the property:
        //   new Owner { AdditionalData = { ["name"] = value } }
        //   new Owner { AdditionalData = { { "name", value } } }
        // Such an assignment binds to the property only inside an object initializer, whose parent is the construction,
        // the assignment of a nested member, or (in code that does not compile) a with expression; each is an
        // expression whose type is the owner's.
        if (assignment.Left is not IdentifierNameSyntax
            || assignment.Right is not InitializerExpressionSyntax entries
            || !IsLibraryExtensionData(context.SemanticModel, assignment.Left, attributes))
        {
            return;
        }

        SyntaxNode ownerInitializerParent = assignment.Parent!.Parent!;
        SyntaxNode owner = ownerInitializerParent is AssignmentExpressionSyntax memberAssignment ? memberAssignment.Left : ownerInitializerParent;
        ITypeSymbol ownerType = context.SemanticModel.GetTypeInfo(owner).Type!;
        foreach (ExpressionSyntax entry in entries.Expressions)
        {
            ExpressionSyntax? name = entry switch
            {
                AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax { ArgumentList.Arguments: { Count: > 0 } entryIndex } } => entryIndex[0].Expression,
                InitializerExpressionSyntax { Expressions: { Count: > 0 } pair } => pair[0],
                _ => null,
            };

            if (name is not null)
            {
                ReportIfShadowing(context, name, ownerType, attributes);
            }
        }
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context, JsonAttributes attributes)
    {
        InvocationExpressionSyntax invocation = (InvocationExpressionSyntax)context.Node;

        // owner.AdditionalData.Add("name", value) or owner.AdditionalData?.TryAdd("name", value)
        if (EventSubscriptionReader.GetReceiver(invocation.Expression) is not { } dictionary
            || !EntryAddingMethodNames.Contains(AnalyzerSymbolHelpers.GetInvokedMethodName(invocation))
            || GetExtensionDataOwnerType(context.SemanticModel, dictionary, attributes) is not { } ownerType
            || context.SemanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method
            || AnalyzerSymbolHelpers.GetArgumentForParameter(invocation, method, "key") is not { } keyArgument)
        {
            return;
        }

        // The key need not be written first: Add(value: value, key: "name") is the same call.
        ReportIfShadowing(context, keyArgument.Expression, ownerType, attributes);
    }

    /// <summary>
    /// Gets the static type of the object that owns an extension-data dictionary an expression reads.
    /// </summary>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="expression">The expression that reads the dictionary.</param>
    /// <param name="attributes">The serialization attributes of the compilation.</param>
    /// <returns>The owner's type, or <see langword="null"/> when the expression is not one of the library's extension-data dictionaries.</returns>
    /// <remarks>
    /// The dictionary is read as BIDI022 reads it: through parentheses and the null-forgiving operator, as a member
    /// access (<c>owner.AdditionalData</c>), a member binding (<c>owner?.AdditionalData</c>), or a bare name on the
    /// implicit <c>this</c>.
    /// </remarks>
    private static ITypeSymbol? GetExtensionDataOwnerType(SemanticModel semanticModel, ExpressionSyntax expression, JsonAttributes attributes)
    {
        ExpressionSyntax dictionary = AnalyzerSymbolHelpers.UnwrapKeepingType(expression);
        if (dictionary is not (MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or IdentifierNameSyntax)
            || !IsLibraryExtensionData(semanticModel, dictionary, attributes))
        {
            return null;
        }

        return dictionary switch
        {
            MemberAccessExpressionSyntax memberAccess => semanticModel.GetTypeInfo(memberAccess.Expression).Type,
            MemberBindingExpressionSyntax memberBinding => semanticModel.GetTypeInfo(memberBinding.Ancestors().OfType<ConditionalAccessExpressionSyntax>().First(conditionalAccess => conditionalAccess.WhenNotNull.Span.Contains(memberBinding.Span)).Expression).Type,
            _ => semanticModel.GetEnclosingSymbol(dictionary.SpanStart)!.ContainingType,
        };
    }

    /// <summary>
    /// Determines whether an expression reads one of the library's extension-data dictionaries.
    /// </summary>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="expression">The expression.</param>
    /// <param name="attributes">The serialization attributes of the compilation.</param>
    /// <returns><see langword="true"/> if the expression is a library property marked with <c>[JsonExtensionData]</c>; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Every such dictionary the library lets a caller write to is checked for this collision when its owner is sent.
    /// The receiver is rejected by its written name before it is bound, as BIDI022 rejects it: every
    /// <c>x.y[k] = v</c> and <c>x.y.Add(...)</c> in a compilation reaches this method, and nearly all of them name
    /// something other than one of the library's extension-data properties.
    /// </remarks>
    private static bool IsLibraryExtensionData(SemanticModel semanticModel, ExpressionSyntax expression, JsonAttributes attributes)
    {
        return AnalyzerSymbolHelpers.ExtensionDataPropertyNames.Contains(expression.GetLastToken().ValueText)
            && semanticModel.GetSymbolInfo(expression).Symbol is IPropertySymbol property
            && AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(property.ContainingType)
            && GetAttribute(property, attributes.ExtensionData) is not null;
    }

    private static void ReportIfShadowing(SyntaxNodeAnalysisContext context, ExpressionSyntax nameExpression, ITypeSymbol ownerType, JsonAttributes attributes)
    {
        // A command writes only its id, method and params; its other properties are not part of what it sends.
        if (context.SemanticModel.GetConstantValue(nameExpression) is not { HasValue: true, Value: string name }
            || !(IsLibraryCommand(ownerType) ? CommandPropertyNames.Contains(name) : GetSerializedPropertyNames(ownerType, attributes).Contains(name)))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, nameExpression.GetLocation(), name, ownerType.Name));
    }

    /// <summary>
    /// Gets the names a type's own properties are written under.
    /// </summary>
    /// <param name="type">The static type of the object that owns the dictionary.</param>
    /// <param name="attributes">The serialization attributes of the compilation.</param>
    /// <returns>The serialized property names.</returns>
    /// <remarks>
    /// This mirrors the metadata the serializer builds: an instance property with a getter that is public or marked
    /// <c>[JsonInclude]</c>, and is not always ignored, is written under its <c>[JsonPropertyName]</c> or, failing that,
    /// its own name. An override that is ignored keeps the property it overrides from being written, and one that is
    /// renamed is written under both names. The library sets no naming policy. The static type is used, so a name only a derived type writes
    /// is not seen; nor is a name the library writes through a member internal to it, such as the shim that omits an
    /// empty optional list, because a referenced assembly's internal members are not imported into the compilation.
    /// Either can miss a collision, but neither reports one that is not there.
    /// </remarks>
    private static HashSet<string> GetSerializedPropertyNames(ITypeSymbol type, JsonAttributes attributes)
    {
        HashSet<string> names = new(StringComparer.Ordinal);

        // The properties that a more derived override, which is ignored, keeps from being written.
        HashSet<IPropertySymbol> suppressed = new(SymbolEqualityComparer.Default);
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            foreach (IPropertySymbol property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (suppressed.Contains(property) || IsIgnoredWhenWriting(GetInheritedAttribute(property, attributes.Ignore)))
                {
                    if (property.OverriddenProperty is { } overridden)
                    {
                        suppressed.Add(overridden);
                    }

                    continue;
                }

                if (property.IsStatic
                    || property.IsIndexer
                    || property.GetMethod is null
                    || (property.GetMethod.DeclaredAccessibility != Accessibility.Public && GetAttribute(property, attributes.Include) is null)
                    || GetAttribute(property, attributes.ExtensionData) is not null)
                {
                    continue;
                }

                // A name attribute written without its argument does not compile, and leaves the property's own name.
                string? declaredName = GetAttribute(property, attributes.PropertyName)?.ConstructorArguments.FirstOrDefault().Value as string;
                names.Add(declaredName ?? property.Name);
            }
        }

        return names;
    }

    private static bool IsIgnoredWhenWriting(AttributeData? ignore)
    {
        if (ignore is null)
        {
            return false;
        }

        // No condition named means JsonIgnoreCondition.Always; a condition such as WhenWritingNull still writes the name.
        object? condition = ignore.NamedArguments.FirstOrDefault(argument => argument.Key == "Condition").Value.Value;
        return condition is null or JsonIgnoreConditionAlways or JsonIgnoreConditionWhenWriting;
    }

    private static bool IsLibraryCommand(ITypeSymbol type)
    {
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (AnalyzerSymbolHelpers.IsLibraryTypeNamed(current, "Command"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets an attribute from a property or from a property it overrides: an override of the library's ignored
    /// <c>MethodName</c> is ignored too.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <param name="attributeType">The attribute type.</param>
    /// <returns>The attribute, or <see langword="null"/>.</returns>
    private static AttributeData? GetInheritedAttribute(IPropertySymbol property, INamedTypeSymbol? attributeType)
    {
        for (IPropertySymbol? current = property; current is not null; current = current.OverriddenProperty)
        {
            if (GetAttribute(current, attributeType) is { } attribute)
            {
                return attribute;
            }
        }

        return null;
    }

    private static AttributeData? GetAttribute(IPropertySymbol property, INamedTypeSymbol? attributeType)
    {
        return property.GetAttributes().FirstOrDefault(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeType));
    }

    /// <summary>
    /// The System.Text.Json attribute types that decide which properties a type serializes, and under what names.
    /// </summary>
    private sealed class JsonAttributes
    {
        public JsonAttributes(INamedTypeSymbol? extensionData, INamedTypeSymbol? ignore, INamedTypeSymbol? include, INamedTypeSymbol? propertyName)
        {
            this.ExtensionData = extensionData;
            this.Ignore = ignore;
            this.Include = include;
            this.PropertyName = propertyName;
        }

        public INamedTypeSymbol? ExtensionData { get; }

        public INamedTypeSymbol? Ignore { get; }

        public INamedTypeSymbol? Include { get; }

        public INamedTypeSymbol? PropertyName { get; }
    }
}
