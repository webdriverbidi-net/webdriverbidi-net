// <copyright file="BiDiDriver037_UnsettableDeserializedPropertyAnalyzer.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Analyzer that detects a property of a <c>CommandResult</c> or <c>WebDriverBiDiEventArgs</c> type that is
/// mapped to a JSON name but that the deserializer cannot set, because the property or its setter is not
/// public and the property is not marked <c>[JsonInclude]</c>. The remote end's value is discarded in
/// silence and the property keeps its default.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver037_UnsettableDeserializedPropertyAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI037";

    private const string Category = "Usage";

    // JsonIgnoreCondition.Always, which is also what [JsonIgnore] means when no condition is named.
    private const int JsonIgnoreConditionAlways = 1;

    private const int JsonIgnoreConditionWhenReading = 5;

    private const int JsonObjectCreationHandlingPopulate = 1;

    private static readonly LocalizableString Title = "Deserialized property the serializer cannot set";

    private static readonly LocalizableString MessageFormat = "'{0}' is mapped to the JSON name '{1}', but {2}, so deserializing {3} leaves it at its default value. Mark it with [JsonInclude].";

    private static readonly LocalizableString Description = "System.Text.Json reads and writes a non-public property, or a public property with a non-public setter, only when it is marked with [JsonInclude]. A command result or event args type is built by deserializing the remote end's response, so such a property without the attribute is never assigned: the value arrives, is matched to nothing, and is silently discarded, leaving the property at its default. The library's own result types carry [JsonPropertyName], [JsonInclude] and an internal setter together for this reason.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi037");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(compilationStart =>
        {
            DeserializedTypeSymbols symbols = new(compilationStart.Compilation);

            // A compilation that references neither base type declares no type this rule judges.
            if (symbols.CommandResult is null && symbols.EventArgs is null)
            {
                return;
            }

            compilationStart.RegisterSymbolAction(symbolContext => AnalyzeProperty(symbolContext, symbols), SymbolKind.Property);
        });
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context, DeserializedTypeSymbols symbols)
    {
        IPropertySymbol property = (IPropertySymbol)context.Symbol;

        // A partial property is seen once for each of its two parts, which share their attributes and accessors; it
        // is judged through its defining part.
        if (property.IsStatic || property.IsIndexer || property.PartialDefinitionPart is not null)
        {
            return;
        }

        // The name attribute is what marks the property as one the remote end's payload fills. A
        // property without it may be anything, including state the type computes for itself.
        AttributeData? nameAttribute = GetAttribute(property, symbols.PropertyName);
        string? jsonName = nameAttribute?.ConstructorArguments.FirstOrDefault().Value as string;
        if (jsonName is null
            || GetAttribute(property, symbols.Include) is not null
            || IsIgnoredWhenReading(GetAttribute(property, symbols.Ignore))
            || !IsDeserializedType(property.ContainingType, symbols))
        {
            return;
        }

        // Only a property the serializer would otherwise assign is reported: [JsonInclude] gives the
        // serializer an existing setter to use, and cannot conjure one.
        if (property.SetMethod is not { } setter)
        {
            return;
        }

        string reason = property.DeclaredAccessibility != Accessibility.Public
            ? "the property is not public"
            : setter.DeclaredAccessibility != Accessibility.Public
                ? "its setter is not public"
                : string.Empty;
        if (reason.Length == 0)
        {
            return;
        }

        if (property.DeclaredAccessibility == Accessibility.Public && IsPopulated(property, symbols))
        {
            return;
        }

        // The serializer binds a constructor parameter only to a public property. An abstract type is built through a
        // type that derives from it, whose constructor may carry the value.
        INamedTypeSymbol type = property.ContainingType;
        if (property.DeclaredAccessibility == Accessibility.Public
            && (IsSetByConstructor(type, property.Name, symbols)
                || (type.IsAbstract && GetDeclaredTypes(context.Compilation.Assembly.GlobalNamespace).Any(candidate => DerivesFrom(candidate, type) && IsSetByConstructor(candidate, property.Name, symbols)))))
        {
            return;
        }

        // Reported on the declaration that carries the name attribute, which for a partial property may be either part;
        // that is where the fix adds [JsonInclude]. A property with a setter to report is always declared as one.
        PropertyDeclarationSyntax declaration = nameAttribute!.ApplicationSyntaxReference!.GetSyntax(context.CancellationToken).FirstAncestorOrSelf<PropertyDeclarationSyntax>()!;
        context.ReportDiagnostic(Diagnostic.Create(Rule, declaration.Identifier.GetLocation(), property.Name, jsonName, reason, property.ContainingType.Name));
    }

    /// <summary>
    /// Determines whether a type is one the library builds by deserializing a payload from the remote end.
    /// </summary>
    /// <param name="type">The type that declares the property.</param>
    /// <param name="symbols">The types this rule matches against.</param>
    /// <returns><see langword="true"/> if the type is a command result or event args type.</returns>
    /// <remarks>
    /// A type a result merely holds -- a DTO named by one of its properties -- is deserialized just as
    /// surely, but is reached only through the property's type and is not judged here. A type-level
    /// <c>[JsonConverter]</c> takes the type's construction away from the serializer's property metadata
    /// altogether, so a type that declares one is not judged either.
    /// </remarks>
    private static bool IsDeserializedType(INamedTypeSymbol type, DeserializedTypeSymbols symbols)
    {
        if (type.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.Converter)))
        {
            return false;
        }

        for (INamedTypeSymbol? current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, symbols.CommandResult)
                || SymbolEqualityComparer.Default.Equals(current, symbols.EventArgs))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether the constructor the serializer would use assigns a property itself.
    /// </summary>
    /// <param name="type">The type the serializer constructs.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="symbols">The types this rule matches against.</param>
    /// <returns><see langword="true"/> if a constructor parameter carries the property's value.</returns>
    /// <remarks>
    /// A parameter whose name matches the property, case insensitively, is bound to it.
    /// </remarks>
    private static bool IsSetByConstructor(INamedTypeSymbol type, string propertyName, DeserializedTypeSymbols symbols)
    {
        return SerializableTypeReader.GetDeserializationConstructor(type, symbols.Constructor) is { } constructor
            && constructor.Parameters.Any(parameter => string.Equals(parameter.Name, propertyName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Determines whether the serializer adds to the value a property already holds, rather than assigning it another.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <param name="symbols">The types this rule matches against.</param>
    /// <returns><see langword="true"/> if <c>[JsonObjectCreationHandling]</c> asks for that; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// The attribute on the property decides over one on its type, which applies only to the properties whose value can
    /// be added to: a string, an array, a value type and <see cref="object"/> cannot.
    /// </remarks>
    private static bool IsPopulated(IPropertySymbol property, DeserializedTypeSymbols symbols)
    {
        if (GetAttribute(property, symbols.CreationHandling) is { } propertyHandling)
        {
            return AsksToPopulate(propertyHandling);
        }

        return property.Type is { IsReferenceType: true, TypeKind: not TypeKind.Array, SpecialType: not (SpecialType.System_String or SpecialType.System_Object) }
            && GetAttribute(property.ContainingType, symbols.CreationHandling) is { } typeHandling
            && AsksToPopulate(typeHandling);
    }

    private static bool AsksToPopulate(AttributeData creationHandling)
    {
        return creationHandling.ConstructorArguments.Any(handling => handling.Value is JsonObjectCreationHandlingPopulate);
    }

    private static IEnumerable<INamedTypeSymbol> GetDeclaredTypes(INamespaceOrTypeSymbol container)
    {
        foreach (INamespaceOrTypeSymbol member in container.GetMembers().OfType<INamespaceOrTypeSymbol>())
        {
            if (member is INamedTypeSymbol type)
            {
                yield return type;
            }

            foreach (INamedTypeSymbol nested in GetDeclaredTypes(member))
            {
                yield return nested;
            }
        }
    }

    private static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol baseType)
    {
        for (INamedTypeSymbol? current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, baseType))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsIgnoredWhenReading(AttributeData? ignore)
    {
        if (ignore is null)
        {
            return false;
        }

        // No condition named means JsonIgnoreCondition.Always; a condition such as WhenWritingNull still maps the name.
        object? condition = ignore.NamedArguments.FirstOrDefault(argument => argument.Key == "Condition").Value.Value;
        return condition is null or JsonIgnoreConditionAlways or JsonIgnoreConditionWhenReading;
    }

    private static AttributeData? GetAttribute(ISymbol symbol, INamedTypeSymbol? attributeType)
    {
        return symbol.GetAttributes().FirstOrDefault(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeType));
    }

    /// <summary>
    /// The types that decide whether a property is deserialized, and how.
    /// </summary>
    private sealed class DeserializedTypeSymbols
    {
        public DeserializedTypeSymbols(Compilation compilation)
        {
            // A symbol that is absent from the compilation is null here, and then simply matches nothing.
            this.CommandResult = compilation.GetTypeByMetadataName("WebDriverBiDi.CommandResult");
            this.EventArgs = compilation.GetTypeByMetadataName("WebDriverBiDi.WebDriverBiDiEventArgs");
            this.Constructor = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonConstructorAttribute");
            this.Converter = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonConverterAttribute");
            this.CreationHandling = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonObjectCreationHandlingAttribute");
            this.Ignore = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIgnoreAttribute");
            this.Include = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIncludeAttribute");
            this.PropertyName = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonPropertyNameAttribute");
        }

        public INamedTypeSymbol? CommandResult { get; }

        public INamedTypeSymbol? EventArgs { get; }

        public INamedTypeSymbol? Constructor { get; }

        public INamedTypeSymbol? Converter { get; }

        public INamedTypeSymbol? CreationHandling { get; }

        public INamedTypeSymbol? Ignore { get; }

        public INamedTypeSymbol? Include { get; }

        public INamedTypeSymbol? PropertyName { get; }
    }
}
