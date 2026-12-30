// <copyright file="BiDiDriver042_UnregisteredSerializableTypeAnalyzer.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Analyzer that detects, in a project published with native AOT or trimming, a custom command parameters, command
/// result or event payload type that no <c>[JsonSerializable]</c> attribute in the project names.
/// </summary>
/// <remarks>
/// Without reflection, the transport serializes and deserializes a custom module's types only through metadata a
/// registered source-generated context supplies. A type missing from every context fails at run time, on the first
/// command or event that uses it. BIDI034 reports the inverse mistake, a library envelope type named in a context.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver042_UnregisteredSerializableTypeAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI042";

    private const string Category = "Reliability";

    private static readonly string[] EventRegistrationMethodNames = ["RegisterObservableEvent", "RegisterObservableEventPrefix", "RegisterEvent", "RegisterEventPrefix"];

    private static readonly LocalizableString Title = "Custom protocol type missing from a serializer context";

    private static readonly LocalizableString MessageFormat = "'{0}' is {1} that no [JsonSerializable] attribute in this project names, so it cannot be serialized under native AOT or trimming. Add it to a JsonSerializerContext and register that context with RegisterTypeInfoResolver.";

    private static readonly LocalizableString Description = "Under native AOT or trimming, the transport serializes a custom module's command parameters, and deserializes its command results and event payloads, only through metadata from a registered source-generated JsonSerializerContext. A type that no context names fails at run time, on the first command or event that uses it.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi042",
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(compilationStart =>
        {
            // The .NET SDK sets these for PublishAot and IsAotCompatible, and for PublishTrimmed and IsTrimmable. With
            // reflection available, the serializer handles these types without any context.
            if (!IsEnabled(compilationStart.Options.AnalyzerConfigOptionsProvider.GlobalOptions, "build_property.EnableAotAnalyzer")
                && !IsEnabled(compilationStart.Options.AnalyzerConfigOptionsProvider.GlobalOptions, "build_property.EnableTrimAnalyzer"))
            {
                return;
            }

            Compilation compilation = compilationStart.Compilation;
            if (compilation.GetTypeByMetadataName("WebDriverBiDi.CommandParameters") is not { } commandParametersType)
            {
                return;
            }

            // The library depends on System.Text.Json, so a compilation that references the library references it too.
            LibraryTypes types = new(
                commandParametersType,
                compilation.GetTypeByMetadataName("WebDriverBiDi.CommandParameters`1")!,
                compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonSerializerContext")!,
                compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonSerializableAttribute")!,
                compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonDerivedTypeAttribute")!,
                compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIncludeAttribute")!);

            // Each type the project must register, with the kind of type it is, and each type a context names.
            ConcurrentDictionary<INamedTypeSymbol, string> requiredTypes = new(SymbolEqualityComparer.Default);
            ConcurrentDictionary<ITypeSymbol, byte> registeredTypes = new(SymbolEqualityComparer.Default);

            compilationStart.RegisterSymbolAction(
                symbolContext => CollectFromType((INamedTypeSymbol)symbolContext.Symbol, compilation, types, requiredTypes, registeredTypes),
                SymbolKind.NamedType);
            compilationStart.RegisterOperationAction(
                operationContext => CollectEventPayloadType((IInvocationOperation)operationContext.Operation, compilation, requiredTypes),
                OperationKind.Invocation);
            compilationStart.RegisterCompilationEndAction(endContext =>
            {
                HashSet<ITypeSymbol> reachableTypes = GetReachableTypes(registeredTypes.Keys, compilation, types);
                foreach (KeyValuePair<INamedTypeSymbol, string> required in requiredTypes.Where(required => !reachableTypes.Contains(required.Key)))
                {
                    endContext.ReportDiagnostic(Diagnostic.Create(Rule, required.Key.Locations[0], required.Key.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), required.Value));
                }
            });
        });
    }

    /// <summary>
    /// Gets every type a context's registered roots give metadata for: the roots, the element types of arrays, the type
    /// arguments of generic types, the types <c>[JsonDerivedType]</c> names, and the types of the properties and
    /// serializable fields of the project's own types, base types included.
    /// </summary>
    /// <param name="registeredTypes">The types the project's contexts name.</param>
    /// <param name="compilation">The compilation.</param>
    /// <param name="types">The library and serializer types.</param>
    /// <returns>The reachable types.</returns>
    /// <remarks>
    /// The source generator produces metadata for everything reachable from its roots, so a type a registered type
    /// holds needs no attribute of its own. Every property is followed, whether or not the serializer writes it, so the
    /// set may hold more than the generator does; that can only miss a report, never make one.
    /// </remarks>
    private static HashSet<ITypeSymbol> GetReachableTypes(IEnumerable<ITypeSymbol> registeredTypes, Compilation compilation, LibraryTypes types)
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

            foreach (ITypeSymbol derivedType in GetTypesNamedByAttribute(named, types.DerivedTypeAttribute))
            {
                pending.Push(derivedType);
            }

            for (INamedTypeSymbol? current = named; current is not null && IsDeclaredIn(current, compilation); current = current.BaseType)
            {
                foreach (IPropertySymbol property in current.GetMembers().OfType<IPropertySymbol>().Where(property => !property.IsStatic))
                {
                    pending.Push(property.Type);
                }

                foreach (IFieldSymbol field in current.GetMembers().OfType<IFieldSymbol>().Where(field => MayBeSerialized(field, types.IncludeAttribute)))
                {
                    pending.Push(field.Type);
                }
            }
        }

        return reachable;
    }

    // A public field is serialized where a context sets IncludeFields, and one marked [JsonInclude] everywhere.
    private static bool MayBeSerialized(IFieldSymbol field, INamedTypeSymbol includeAttribute)
    {
        return !field.IsStatic
            && (field.DeclaredAccessibility == Accessibility.Public
                || field.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, includeAttribute)));
    }

    private static bool IsEnabled(AnalyzerConfigOptions options, string propertyName)
    {
        return options.TryGetValue(propertyName, out string? value) && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    private static void CollectFromType(
        INamedTypeSymbol type,
        Compilation compilation,
        LibraryTypes types,
        ConcurrentDictionary<INamedTypeSymbol, string> requiredTypes,
        ConcurrentDictionary<ITypeSymbol, byte> registeredTypes)
    {
        if (DerivesFrom(type, types.SerializerContext))
        {
            foreach (ITypeSymbol registeredType in GetTypesNamedByAttribute(type, types.SerializableAttribute))
            {
                registeredTypes.TryAdd(registeredType, 0);
            }

            return;
        }

        // An abstract or open generic type is never itself serialized; its concrete closed types are.
        if (type.IsAbstract || type.IsGenericType || !DerivesFrom(type, types.CommandParameters))
        {
            return;
        }

        requiredTypes.TryAdd(type, "a command parameters type");
        for (INamedTypeSymbol? current = type.BaseType; current is not null; current = current.BaseType)
        {
            // CommandParameters<TResult> constrains its argument to a class deriving from CommandResult, but code that
            // does not compile may name anything, an array included.
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, types.CommandParametersOfResult)
                && current.TypeArguments[0] is INamedTypeSymbol resultType
                && IsDeclaredIn(resultType, compilation))
            {
                requiredTypes.TryAdd(resultType, "a command result type");
            }
        }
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

    private static void CollectEventPayloadType(IInvocationOperation invocation, Compilation compilation, ConcurrentDictionary<INamedTypeSymbol, string> requiredTypes)
    {
        // The first type argument is the payload the transport deserializes: the event args type itself, or the data
        // a converter turns into event args. Every library method of these names is generic. A consumer's own overload
        // on a derived driver or module host is not judged, and neither is a type no attribute can name (Envelope<T>).
        IMethodSymbol method = invocation.TargetMethod;
        if (EventRegistrationMethodNames.Contains(method.Name)
            && AnalyzerSymbolHelpers.IsLibraryOperation(method)
            && method.TypeArguments[0] is INamedTypeSymbol payloadType
            && IsDeclaredIn(payloadType, compilation)
            && !ContainsTypeParameter(payloadType))
        {
            requiredTypes.TryAdd(payloadType, "an event payload type");
        }
    }

    private static bool ContainsTypeParameter(ITypeSymbol type)
    {
        return type is ITypeParameterSymbol
            || (type is IArrayTypeSymbol array && ContainsTypeParameter(array.ElementType))
            || (type is INamedTypeSymbol named && (named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType is not null && ContainsTypeParameter(named.ContainingType))));
    }

    private static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol baseType)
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

    private static bool IsDeclaredIn(INamedTypeSymbol type, Compilation compilation)
    {
        // The compiler places a type that does not resolve in the project's own assembly, but nothing declares it.
        return type.TypeKind != TypeKind.Error && SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly);
    }

    private sealed class LibraryTypes
    {
        public LibraryTypes(INamedTypeSymbol commandParameters, INamedTypeSymbol commandParametersOfResult, INamedTypeSymbol serializerContext, INamedTypeSymbol serializableAttribute, INamedTypeSymbol derivedTypeAttribute, INamedTypeSymbol includeAttribute)
        {
            this.CommandParameters = commandParameters;
            this.CommandParametersOfResult = commandParametersOfResult;
            this.SerializerContext = serializerContext;
            this.SerializableAttribute = serializableAttribute;
            this.DerivedTypeAttribute = derivedTypeAttribute;
            this.IncludeAttribute = includeAttribute;
        }

        public INamedTypeSymbol CommandParameters { get; }

        public INamedTypeSymbol CommandParametersOfResult { get; }

        public INamedTypeSymbol SerializerContext { get; }

        public INamedTypeSymbol SerializableAttribute { get; }

        public INamedTypeSymbol DerivedTypeAttribute { get; }

        public INamedTypeSymbol IncludeAttribute { get; }
    }
}
