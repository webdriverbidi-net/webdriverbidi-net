// <copyright file="BiDiDriver042AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver042 analyzer.
/// </summary>
/// <remarks>
/// The analyzer reads the trim and AOT analyzer properties the .NET SDK makes visible to analyzers, which these tests
/// supply through a global analyzer configuration. The contexts are declared abstract because the source generator does
/// not run here; the analyzer reads only their attributes.
/// </remarks>
public class BiDiDriver042AnalyzerTests
{
    [Fact]
    public async Task NotAotOrTrimEnabled_NoDiagnostic()
    {
        // With reflection available, the serializer handles these types without any context.
        string testCode = """
            using System;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record CustomResult : CommandResult;

                public record CustomEventArgs : WebDriverBiDiEventArgs;

                public class CustomParameters : CommandParameters<CustomResult>
                {
                    public override string MethodName => "custom.command";
                }

                public class CustomModule : Module
                {
                    private readonly ObservableEventSource<CustomEventArgs> onCustomEvent = new("custom.event");

                    public CustomModule(IBiDiModuleHost driver)
                        : base(driver)
                    {
                        this.RegisterObservableEvent(this.onCustomEvent);
                    }

                    public override string ModuleName => "custom";
                }
            }
            """;

        await VerifyAsync(testCode, null);
    }

    [Fact]
    public async Task AotEnabled_UnregisteredTypes_ReportWarnings()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record {|#1:CustomResult|} : CommandResult;

                public record {|#2:CustomEventArgs|} : WebDriverBiDiEventArgs;

                public class {|#0:CustomParameters|} : CommandParameters<CustomResult>
                {
                    public override string MethodName => "custom.command";
                }

                public class CustomModule : Module
                {
                    private readonly ObservableEventSource<CustomEventArgs> onCustomEvent = new("custom.event");

                    public CustomModule(IBiDiModuleHost driver)
                        : base(driver)
                    {
                        this.RegisterObservableEvent(this.onCustomEvent);
                    }

                    public override string ModuleName => "custom";
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n", Expect("CustomParameters", "a command parameters type"), Expect("CustomResult", "a command result type", 1), Expect("CustomEventArgs", "an event payload type", 2));
    }

    [Fact]
    public async Task TrimEnabled_TypeMissingFromContext_ReportsWarning()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record CustomResult : CommandResult;

                public record {|#0:CustomEventArgs|} : WebDriverBiDiEventArgs;

                public class CustomParameters : CommandParameters<CustomResult>
                {
                    public override string MethodName => "custom.command";
                }

                public class CustomModule : Module
                {
                    private readonly ObservableEventSource<CustomEventArgs> onCustomEvent = new("custom.event");

                    public CustomModule(IBiDiModuleHost driver)
                        : base(driver)
                    {
                        this.RegisterObservableEvent(this.onCustomEvent);
                    }

                    public override string ModuleName => "custom";
                }

                [JsonSerializable(typeof(CustomParameters))]
                [JsonSerializable(typeof(CustomResult))]
                public abstract partial class CustomContext : JsonSerializerContext
                {
                    protected CustomContext()
                        : base(null)
                    {
                    }
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = false\nbuild_property.EnableTrimAnalyzer = true\n", Expect("CustomEventArgs", "an event payload type"));
    }

    [Fact]
    public async Task AotEnabled_AllTypesRegistered_NoDiagnostic()
    {
        // An attribute without a type, as while one is being typed, and an attribute of another kind are ignored.
        string testCode = """
            using System;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record CustomResult : CommandResult;

                public record CustomEventArgs : WebDriverBiDiEventArgs;

                public class CustomParameters : CommandParameters<CustomResult>
                {
                    public override string MethodName => "custom.command";
                }

                public class CustomModule : Module
                {
                    private readonly ObservableEventSource<CustomEventArgs> onCustomEvent = new("custom.event");

                    public CustomModule(IBiDiModuleHost driver)
                        : base(driver)
                    {
                        this.RegisterObservableEvent(this.onCustomEvent);
                    }

                    public override string ModuleName => "custom";
                }

                [JsonSerializable(typeof(CustomParameters))]
                [JsonSerializable(typeof(CustomResult))]
                [JsonSerializable(typeof(CustomEventArgs))]
                [JsonSerializable(null)]
                [Obsolete]
                public abstract partial class CustomContext : JsonSerializerContext
                {
                    protected CustomContext()
                        : base(null)
                    {
                    }
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n");
    }

    [Fact]
    public async Task AotEnabled_TypesThatNeedNoRegistration_NoDiagnostic()
    {
        // An abstract or open generic parameters type is never serialized itself, and a library result type is in the
        // library's own context.
        string testCode = """
            using System;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record CustomResult : CommandResult;

                public abstract class CustomParametersBase<TResult> : CommandParameters<TResult>
                    where TResult : CommandResult
                {
                }

                public class GenericParameters<TResult> : CommandParameters<TResult>
                    where TResult : CommandResult
                {
                    public override string MethodName => "custom.generic";
                }

                public class ConcreteParameters : CustomParametersBase<CustomResult>
                {
                    public override string MethodName => "custom.concrete";
                }

                public class EmptyResultParameters : CommandParameters<EmptyResult>
                {
                    public override string MethodName => "custom.empty";
                }

                [JsonSerializable(typeof(ConcreteParameters))]
                [JsonSerializable(typeof(CustomResult))]
                [JsonSerializable(typeof(EmptyResultParameters))]
                public abstract partial class CustomContext : JsonSerializerContext
                {
                    protected CustomContext()
                        : base(null)
                    {
                    }
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n");
    }

    [Fact]
    public async Task AotEnabled_ParametersDerivedFromNonGenericBase_ReportsWarning()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public abstract class RawParameters : CommandParameters
                {
                    public override Type ResponseType => typeof(CommandResult);
                }

                public class {|#0:ConcreteRawParameters|} : RawParameters
                {
                    public override string MethodName => "custom.raw";
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n", Expect("ConcreteRawParameters", "a command parameters type"));
    }

    [Fact]
    public async Task AotEnabled_EventPayloadTypes_ReportWarnings()
    {
        // The payload is the first type argument: the data a converter turns into event args, which need no
        // registration of their own. A type parameter, a library payload type, and a method of the same name on an
        // unrelated type are not judged.
        string testCode = """
            using System;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class {|#0:CustomEventData|}
                {
                }

                public record CustomEventArgs : WebDriverBiDiEventArgs;

                public record {|#1:DriverEventData|};

                public record {|#2:PrefixEventData|} : WebDriverBiDiEventArgs;

                public record {|#3:DriverPrefixEventData|};

                public class Unrelated
                {
                    public void RegisterEvent<T>(string name)
                    {
                    }
                }

                public class CustomModule : Module
                {
                    private readonly ObservableEventSource<CustomEventArgs> onCustomEvent = new("custom.event");
                    private readonly ObservableEventSource<PrefixEventData> onPrefixEvent = new("custom");

                    public CustomModule(IBiDiModuleHost driver)
                        : base(driver)
                    {
                        this.RegisterObservableEvent<CustomEventData, CustomEventArgs>(this.onCustomEvent, data => new CustomEventArgs());
                        this.RegisterObservableEventPrefix("custom.", this.onPrefixEvent);
                        driver.RegisterEventPrefix<DriverPrefixEventData>("other.", info => Task.CompletedTask);
                        driver.RegisterEvent<DriverEventData>("custom.driverEvent", info => Task.CompletedTask);
                        new Unrelated().RegisterEvent<CustomEventArgs>("custom.unrelated");
                        driver.RegisterEvent<WebDriverBiDi.Log.EntryAddedEventArgs>("custom.libraryPayload", info => Task.CompletedTask);
                    }

                    public override string ModuleName => "custom";

                    public void Register<TArgs>(ObservableEventSource<TArgs> source)
                        where TArgs : WebDriverBiDiEventArgs
                    {
                        this.RegisterObservableEvent(source);
                    }
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n", Expect("CustomEventData", "an event payload type"), Expect("DriverEventData", "an event payload type", 1), Expect("PrefixEventData", "an event payload type", 2), Expect("DriverPrefixEventData", "an event payload type", 3));
    }

    [Fact]
    public async Task AotEnabled_NonGenericRegisterEventOverload_NoDiagnosticAndNoException()
    {
        // A consumer's own overload of RegisterEvent, on a derived driver or on its own module host, need not be
        // generic. It has no payload type argument to judge, and must not be read as though it had one.
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class ScriptedDriver : BiDiDriver
                {
                    public void RegisterEvent(string eventName)
                    {
                        this.RegisterEvent<string>(eventName, info => Task.CompletedTask);
                    }
                }

                public class RecordingHost : IBiDiModuleHost
                {
                    public Task<T> ExecuteCommandAsync<T>(CommandParameters<T> commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
                        where T : CommandResult => Task.FromResult<T>(null!);

                    public Task<T> ExecuteCommandAsync<T>(CommandParameters commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
                        where T : CommandResult => Task.FromResult<T>(null!);

                    public void RegisterEvent<T>(string eventName, Func<EventInfo<T>, Task> eventInvoker)
                    {
                    }

                    public void RegisterEventPrefix<T>(string eventNamePrefix, Func<EventInfo<T>, Task> eventInvoker)
                    {
                    }

                    public void RegisterTypeInfoResolver(System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver resolver)
                    {
                    }

                    public void RegisterEvent(string eventName)
                    {
                    }
                }

                public static class Use
                {
                    public static void Run()
                    {
                        new ScriptedDriver().RegisterEvent("custom.ping");
                        new RecordingHost().RegisterEvent("custom.pong");
                    }
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n");
    }

    [Fact]
    public async Task AotEnabled_SerializableAttributeWithoutArgument_NoException()
    {
        // While the attribute's argument is still being typed, the attribute has no constructor argument at all.
        string testCode = """
            using System;
            using System.Text.Json;
            using System.Text.Json.Serialization;
            using System.Text.Json.Serialization.Metadata;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record EditResult : CommandResult;

                [{|CS7036:JsonSerializable|}]
                [JsonSerializable(typeof(EditResult))]
                internal partial class EditContext : JsonSerializerContext
                {
                    public EditContext()
                        : base(null)
                    {
                    }

                    protected override JsonSerializerOptions? GeneratedSerializerOptions => null;

                    public override JsonTypeInfo? GetTypeInfo(Type type) => null;
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n");
    }

    [Fact]
    public async Task AotEnabled_WithoutLibraryReference_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class Parameters
                {
                }
            }
            """;

        await VerifyWithoutLibraryAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n");
    }

    [Fact]
    public async Task AotEnabled_TypesReachableFromRegisteredTypes_ReportOnlyUnreached()
    {
        // The generated context gives metadata for every type reachable from its roots: through a property, a list's
        // type argument, an array's element type, or a base type's property. A type nothing registered reaches still
        // needs registering.
        string testCode = """
            using System.Collections.Generic;
            using System.Text.Json.Serialization;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record ItemResult : CommandResult;

                public record ElementResult : CommandResult;

                public record InheritedResult : CommandResult;

                public record {|#0:UnreachedResult|} : CommandResult;

                public record BaseBatch : CommandResult
                {
                    public InheritedResult? Inherited { get; set; }

                    public static UnreachedResult? Shared { get; set; }
                }

                public interface IExtension
                {
                    string Name { get; }
                }

                public record BatchResult : BaseBatch
                {
                    public List<ItemResult> Items { get; set; } = [];

                    public dynamic? Extra { get; set; }

                    public IExtension? Extension { get; set; }
                }

                public class BatchParameters : CommandParameters<BatchResult>
                {
                    public override string MethodName => "custom.batch";
                }

                public class ItemParameters : CommandParameters<ItemResult>
                {
                    public override string MethodName => "custom.item";
                }

                public class ElementParameters : CommandParameters<ElementResult>
                {
                    public override string MethodName => "custom.element";
                }

                public class InheritedParameters : CommandParameters<InheritedResult>
                {
                    public override string MethodName => "custom.inherited";
                }

                public class UnreachedParameters : CommandParameters<UnreachedResult>
                {
                    public override string MethodName => "custom.unreached";
                }

                [JsonSerializable(typeof(BatchParameters))]
                [JsonSerializable(typeof(BatchResult))]
                [JsonSerializable(typeof(ItemParameters))]
                [JsonSerializable(typeof(ElementParameters))]
                [JsonSerializable(typeof(ElementResult[]))]
                [JsonSerializable(typeof(InheritedParameters))]
                [JsonSerializable(typeof(UnreachedParameters))]
                public abstract partial class CustomContext : JsonSerializerContext
                {
                    protected CustomContext()
                        : base(null)
                    {
                    }
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n", Expect("UnreachedResult", "a command result type"));
    }

    /// <summary>
    /// Tests that a command parameters type naming an array as its result, which does not compile, is still reported
    /// as an unregistered parameters type rather than making the analyzer throw.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AotEnabled_ArrayAsResultType_ReportsOnlyTheParametersType()
    {
        string testCode = """
            using WebDriverBiDi;

            namespace TestApp
            {
                public record CustomResult : CommandResult;

                public class {|#0:{|CS0311:ArrayParameters|}|} : CommandParameters<CustomResult[]>
                {
                    public override string MethodName => "custom.array";
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n", Expect("ArrayParameters", "a command parameters type"));
    }

    private static DiagnosticResult Expect(string typeName, string kind, int location = 0)
    {
        return new DiagnosticResult(BiDiDriver042_UnregisteredSerializableTypeAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(location)
            .WithArguments(typeName, kind);
    }

    private static async Task VerifyAsync(string testCode, string? globalConfig, params DiagnosticResult[] expected)
    {
        RealAssemblyAnalyzerTest<BiDiDriver042_UnregisteredSerializableTypeAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        if (globalConfig is not null)
        {
            testState.TestState.AnalyzerConfigFiles.Add(("/.globalconfig", globalConfig));
        }

        testState.ExpectedDiagnostics.AddRange(expected);
        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    private static async Task VerifyWithoutLibraryAsync(string testCode, string globalConfig)
    {
        CSharpAnalyzerTest<BiDiDriver042_UnregisteredSerializableTypeAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = testCode,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.TestState.AnalyzerConfigFiles.Add(("/.globalconfig", globalConfig));
        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a type <c>[JsonDerivedType]</c> names on a registered type needs no attribute of its own, and that one
    /// it names on a type no context reaches does.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AotEnabled_DerivedTypesOfRegisteredType_ReportsOnlyTheUnreached()
    {
        string testCode = """
            using System.Text.Json.Serialization;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record CustomResult : CommandResult;

                [JsonDerivedType(typeof(NamedParameters))]
                [JsonDerivedType(typeof(TaggedParameters), "tagged")]
                [JsonDerivedType(null!)]
                public abstract class RegisteredBase : CommandParameters<CustomResult>
                {
                    public override string MethodName => "custom.registered";
                }

                public class NamedParameters : RegisteredBase
                {
                }

                public class TaggedParameters : RegisteredBase
                {
                }

                public class {|#0:UnnamedParameters|} : RegisteredBase
                {
                }

                [JsonDerivedType(typeof(UnreachedParameters))]
                public abstract class UnregisteredBase : CommandParameters<CustomResult>
                {
                    public override string MethodName => "custom.unregistered";
                }

                public class {|#1:UnreachedParameters|} : UnregisteredBase
                {
                }

                [JsonSerializable(typeof(RegisteredBase))]
                [JsonSerializable(typeof(CustomResult))]
                public abstract partial class CustomContext : JsonSerializerContext
                {
                    protected CustomContext()
                        : base(null)
                    {
                    }
                }
            }
            """;

        await VerifyAsync(
            testCode,
            "is_global = true\nbuild_property.EnableAotAnalyzer = true\n",
            Expect("UnnamedParameters", "a command parameters type"),
            Expect("UnreachedParameters", "a command parameters type", 1));
    }

    /// <summary>
    /// Tests that an event payload type is judged only when an attribute could name it, and only when the library's
    /// own registration method reads it.
    /// </summary>
    /// <param name="payloadType">The payload type argument.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Envelope<T>")]
    [InlineData("Envelope<T[]>")]
    [InlineData("Envelope<Envelope<T>>")]
    [InlineData("Payload")]
    public async Task AotEnabled_OpenPayloadType_NoDiagnostic(string payloadType)
    {
        await VerifyAsync(CreatePayloadSource($"driver.RegisterEvent<{payloadType}>(\"custom.event\", info => Task.CompletedTask);"), "is_global = true\nbuild_property.EnableAotAnalyzer = true\n");
    }

    /// <summary>
    /// Tests that a payload type passed to a consumer's own method, which only shares the library method's name, is
    /// not judged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AotEnabled_PayloadOfConsumersOwnOverload_NoDiagnostic()
    {
        await VerifyAsync(CreatePayloadSource("driver.RegisterEvent<Envelope<int[]>>(1);"), "is_global = true\nbuild_property.EnableAotAnalyzer = true\n");
    }

    /// <summary>
    /// Tests that a constructed generic payload type, which an attribute can name, is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AotEnabled_ConstructedPayloadType_ReportsWarning()
    {
        await VerifyAsync(
            CreatePayloadSource("driver.RegisterEvent<Envelope<int[]>>(\"custom.event\", info => Task.CompletedTask);"),
            "is_global = true\nbuild_property.EnableAotAnalyzer = true\n",
            Expect("Envelope<int[]>", "an event payload type"));
    }

    /// <summary>
    /// Tests that nothing is reported when the project turns both analyzers off by name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AotAndTrimDisabledByName_NoDiagnostic()
    {
        await VerifyAsync(
            CreatePayloadSource("driver.RegisterEvent<Envelope<int[]>>(\"custom.event\", info => Task.CompletedTask);"),
            "is_global = true\nbuild_property.EnableAotAnalyzer = false\nbuild_property.EnableTrimAnalyzer = false\n");
    }

    /// <summary>
    /// Tests that an attribute of another kind that names a type on a context does not register the type.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AotEnabled_TypeNamedByAnotherAttribute_ReportsWarning()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class {|#0:Payload|}
            {
            }

            [AttributeUsage(AttributeTargets.Class)]
            public sealed class DescribesAttribute : Attribute
            {
                public DescribesAttribute(Type type)
                {
                }
            }

            [Describes(typeof(Payload))]
            public abstract partial class CustomContext : JsonSerializerContext
            {
                protected CustomContext()
                    : base(null)
                {
                }
            }

            public class Registrar
            {
                public void Register(BiDiDriver driver) => driver.RegisterEvent<Payload>("custom.event", info => Task.CompletedTask);
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n", Expect("Payload", "an event payload type"));
    }

    /// <summary>
    /// Tests that the type of a field the serializer can write needs no attribute of its own.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AotEnabled_TypesReachedThroughFields_ReportsOnlyThoseNotSerialized()
    {
        string testCode = """
            using System;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class PublicPart { }

            public class IncludedPart { }

            public class {|#0:PrivatePart|} { }

            public class {|#1:StaticPart|} { }

            public class Payload
            {
                public static StaticPart Shared = new();

                public PublicPart Part = new();

                [JsonInclude]
                internal IncludedPart Included = new();

                [NonSerialized]
                private PrivatePart hidden = new();
            }

            [JsonSourceGenerationOptions(IncludeFields = true)]
            [JsonSerializable(typeof(Payload))]
            public abstract partial class CustomContext : JsonSerializerContext
            {
                protected CustomContext()
                    : base(null)
                {
                }
            }

            public class Registrar
            {
                public void Register(BiDiDriver driver)
                {
                    driver.RegisterEvent<Payload>("custom.payload", info => Task.CompletedTask);
                    driver.RegisterEvent<PublicPart>("custom.public", info => Task.CompletedTask);
                    driver.RegisterEvent<IncludedPart>("custom.included", info => Task.CompletedTask);
                    driver.RegisterEvent<PrivatePart>("custom.private", info => Task.CompletedTask);
                    driver.RegisterEvent<StaticPart>("custom.static", info => Task.CompletedTask);
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n", Expect("PrivatePart", "an event payload type"), Expect("StaticPart", "an event payload type", 1));
    }

    /// <summary>
    /// Tests that a type a registered type enumerates, takes in the constructor the serializer uses, or has as a
    /// property of an interface it inherits needs no attribute of its own.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AotEnabled_TypesReachedThroughCollectionsConstructorsAndInterfaces_ReportsOnlyThoseNotReached()
    {
        string testCode = """
            using System.Collections.Generic;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class Item;

            public class Entry;

            public class Streamed;

            public class Argument;

            public class Marked;

            public class Inherited;

            public class {|#0:OtherArgument|};

            public class {|#1:Ambiguous|};

            public class Bag : List<Item>;

            public class Map : Dictionary<string, Entry>;

            public abstract class Feed : IAsyncEnumerable<Streamed>
            {
                public abstract IAsyncEnumerator<Streamed> GetAsyncEnumerator(System.Threading.CancellationToken cancellationToken = default);
            }

            public class Built(Argument argument)
            {
                public int Count { get; } = argument.GetHashCode();
            }

            public class Chosen
            {
                public Chosen(OtherArgument argument)
                {
                }

                [JsonConstructor]
                public Chosen(Marked marked)
                {
                }
            }

            public class Undecided
            {
                public Undecided(Ambiguous argument)
                {
                }

                public Undecided(int number)
                {
                }
            }

            public interface IBase
            {
                Inherited Value { get; }
            }

            public interface IDerived : IBase;

            [JsonSerializable(typeof(Bag))]
            [JsonSerializable(typeof(Map))]
            [JsonSerializable(typeof(Feed))]
            [JsonSerializable(typeof(Built))]
            [JsonSerializable(typeof(Chosen))]
            [JsonSerializable(typeof(Undecided))]
            [JsonSerializable(typeof(IDerived))]
            public abstract partial class CustomContext : JsonSerializerContext
            {
                protected CustomContext()
                    : base(null)
                {
                }
            }

            public class Registrar
            {
                public void Register(BiDiDriver driver)
                {
                    driver.RegisterEvent<Item>("custom.Item", info => Task.CompletedTask);
                    driver.RegisterEvent<Entry>("custom.Entry", info => Task.CompletedTask);
                    driver.RegisterEvent<Streamed>("custom.Streamed", info => Task.CompletedTask);
                    driver.RegisterEvent<Argument>("custom.Argument", info => Task.CompletedTask);
                    driver.RegisterEvent<Marked>("custom.Marked", info => Task.CompletedTask);
                    driver.RegisterEvent<Inherited>("custom.Inherited", info => Task.CompletedTask);
                    driver.RegisterEvent<OtherArgument>("custom.OtherArgument", info => Task.CompletedTask);
                    driver.RegisterEvent<Ambiguous>("custom.Ambiguous", info => Task.CompletedTask);
                }
            }
            """;

        await VerifyAsync(testCode, "is_global = true\nbuild_property.EnableAotAnalyzer = true\n", Expect("OtherArgument", "an event payload type"), Expect("Ambiguous", "an event payload type", 1));
    }

    private static string CreatePayloadSource(string statement)
    {
        return $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class {|#0:Envelope|}<T>
            {
            }

            public class CustomDriver : BiDiDriver
            {
                public void RegisterEvent<T>(int number)
                {
                }
            }

            public class Registrar<T>
            {
                public void Register(CustomDriver driver)
                {
                    {{statement}}
                }

                public class Payload
                {
                }
            }
            """;
    }
}
