// <copyright file="SerializableTypeReader.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Reads which types source-generated serializer contexts give metadata for, for the rules that apply to projects
/// published with native AOT or trimming.
/// </summary>
internal sealed class SerializableTypeReader
{
    // The value of JsonIgnoreCondition.Always, which is also what an attribute that names no condition means.
    private const int JsonIgnoreConditionAlways = 1;

    private readonly INamedTypeSymbol serializerContext;
    private readonly INamedTypeSymbol serializableAttribute;
    private readonly INamedTypeSymbol derivedTypeAttribute;
    private readonly INamedTypeSymbol includeAttribute;
    private readonly INamedTypeSymbol ignoreAttribute;

    /// <summary>
    /// Initializes a new instance of the <see cref="SerializableTypeReader"/> class.
    /// </summary>
    /// <param name="compilation">A compilation that references the library, and so System.Text.Json, on which the library depends.</param>
    internal SerializableTypeReader(Compilation compilation)
    {
        // Each exists, because the library's own public types use System.Text.Json.
        this.serializerContext = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonSerializerContext")!;
        this.serializableAttribute = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonSerializableAttribute")!;
        this.derivedTypeAttribute = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonDerivedTypeAttribute")!;
        this.includeAttribute = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIncludeAttribute")!;
        this.ignoreAttribute = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIgnoreAttribute")!;
    }

    /// <summary>
    /// Determines whether the project is published with native AOT or trimming, where the serializer cannot use reflection.
    /// </summary>
    /// <param name="options">The analyzer options.</param>
    /// <returns><see langword="true"/> if it is; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// The .NET SDK sets these properties for <c>PublishAot</c> and <c>IsAotCompatible</c>, and for
    /// <c>PublishTrimmed</c> and <c>IsTrimmable</c>.
    /// </remarks>
    internal static bool IsReflectionUnavailable(AnalyzerOptions options)
    {
        AnalyzerConfigOptions globalOptions = options.AnalyzerConfigOptionsProvider.GlobalOptions;
        return IsEnabled(globalOptions, "build_property.EnableAotAnalyzer") || IsEnabled(globalOptions, "build_property.EnableTrimAnalyzer");
    }

    /// <summary>
    /// Determines whether a type derives from another.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="baseType">The base type.</param>
    /// <returns><see langword="true"/> if it does; otherwise <see langword="false"/>.</returns>
    internal static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol baseType)
    {
        for (INamedTypeSymbol? current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a type is a serializer context.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if it is; otherwise <see langword="false"/>.</returns>
    internal bool IsSerializerContext(INamedTypeSymbol type)
    {
        return DerivesFrom(type, this.serializerContext);
    }

    /// <summary>
    /// Gets the types a serializer context's <c>[JsonSerializable]</c> attributes name.
    /// </summary>
    /// <param name="contextType">The serializer context.</param>
    /// <returns>The types.</returns>
    internal IEnumerable<ITypeSymbol> GetRegisteredTypes(INamedTypeSymbol contextType)
    {
        return GetTypesNamedByAttribute(contextType, this.serializableAttribute);
    }

    /// <summary>
    /// Gets every type a context's registered roots give metadata for: the roots, the element types of arrays, the type
    /// arguments of generic types, the types <c>[JsonDerivedType]</c> names, and the types of the properties and
    /// serializable fields of the types whose members are followed, base types included.
    /// </summary>
    /// <param name="registeredTypes">The types the contexts name.</param>
    /// <param name="followsMembers">Determines whether the members of a type are followed.</param>
    /// <returns>The reachable types.</returns>
    /// <remarks>
    /// The source generator produces metadata for everything reachable from its roots, so a type a registered type
    /// holds needs no attribute of its own. Every property that is not always ignored is followed, whether or not the
    /// serializer writes it, so the set may hold more than the generator does; that can only miss a report, never make
    /// one.
    /// </remarks>
    internal HashSet<ITypeSymbol> GetReachableTypes(IEnumerable<ITypeSymbol> registeredTypes, Func<INamedTypeSymbol, bool> followsMembers)
    {
        HashSet<ITypeSymbol> reachable = new(SymbolEqualityComparer.Default);
        Stack<ITypeSymbol> pending = new(registeredTypes);
        while (pending.Count > 0)
        {
            ITypeSymbol type = pending.Pop();
            if (!reachable.Add(type))
            {
                continue;
            }

            if (type is IArrayTypeSymbol array)
            {
                pending.Push(array.ElementType);
                continue;
            }

            if (type is not INamedTypeSymbol named)
            {
                continue;
            }

            foreach (ITypeSymbol typeArgument in named.TypeArguments)
            {
                pending.Push(typeArgument);
            }

            foreach (ITypeSymbol derivedType in GetTypesNamedByAttribute(named, this.derivedTypeAttribute))
            {
                pending.Push(derivedType);
            }

            for (INamedTypeSymbol? current = named; current is not null && followsMembers(current); current = current.BaseType)
            {
                foreach (IPropertySymbol property in current.GetMembers().OfType<IPropertySymbol>().Where(property => !property.IsStatic && !this.IsAlwaysIgnored(property)))
                {
                    pending.Push(property.Type);
                }

                foreach (IFieldSymbol field in current.GetMembers().OfType<IFieldSymbol>().Where(this.MayBeSerialized))
                {
                    pending.Push(field.Type);
                }
            }
        }

        return reachable;
    }

    private static bool IsEnabled(AnalyzerConfigOptions options, string propertyName)
    {
        return options.TryGetValue(propertyName, out string? value) && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the types a type's attributes of one class name in their first argument.
    /// </summary>
    private static IEnumerable<ITypeSymbol> GetTypesNamedByAttribute(INamedTypeSymbol type, INamedTypeSymbol attributeClass)
    {
        // Every constructor of the attributes read here takes the type first, which code under edit may leave null, or
        // leave out altogether while the argument is still being typed.
        return type.GetAttributes()
            .Where(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeClass) && attribute.ConstructorArguments.Length > 0)
            .Select(attribute => attribute.ConstructorArguments[0].Value)
            .OfType<ITypeSymbol>();
    }

    private bool IsAlwaysIgnored(IPropertySymbol property)
    {
        // The attribute's only named argument is its condition.
        return property.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, this.ignoreAttribute)
            && attribute.NamedArguments.All(condition => condition.Value.Value is JsonIgnoreConditionAlways));
    }

    // A public field is serialized where a context sets IncludeFields, and one marked [JsonInclude] everywhere.
    private bool MayBeSerialized(IFieldSymbol field)
    {
        return !field.IsStatic
            && (field.DeclaredAccessibility == Accessibility.Public
                || field.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, this.includeAttribute)));
    }
}
