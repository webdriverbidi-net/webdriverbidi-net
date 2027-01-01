# AOT (Ahead-of-Time) Compatibility

This guide explains how to use WebDriverBiDi.NET in Native AOT compilation scenarios, including how to ensure custom modules work correctly without reflection-based serialization.

## Overview

.NET Native AOT (Ahead-of-Time) compilation produces standalone executables that don't rely on a just-in-time (JIT) compiler at runtime. This improves startup time and reduces memory usage, but it also means that reflection-based features — including `System.Text.Json`'s default serialization — may not work correctly.

WebDriverBiDi.NET supports AOT out of the box for all built-in modules. If you're using custom modules, you'll need to take one additional step to register serialization metadata for your custom types.

The .NET 10 and later builds are the ones marked and analyzed as AOT-compatible. An application that targets .NET 8 or 9 uses the .NET Standard 2.0 build instead. That build is written to work under Native AOT too, but the library is not regularly tested in that configuration: those runtimes are out of support, and the build's `System.Text.Json` dependency does not support them either.

## How AOT Serialization Works

`System.Text.Json` supports AOT through **source-generated serializer contexts**. Instead of using reflection at runtime to inspect types, a source generator produces serialization code at compile time.

WebDriverBiDi.NET ships with a pre-built context, `WebDriverBiDiJsonSerializerContext`, that covers every built-in command, result, and event type. When reflection is unavailable (i.e., in AOT mode), the library's `Transport` automatically uses this context.

## Using Built-in Modules in AOT

If you're only using the built-in modules, no additional configuration is needed. The library handles everything automatically:

[!code-csharp[Built-in Modules in AOT](../../code/advanced/AotCompatibilitySamples.cs#Built-inModulesinAOT)]

## Custom Modules in AOT

When you create a [custom module](custom-modules.md) with your own command parameters, results, or event args, the library's source-generated context doesn't know about those types. In a JIT environment this isn't a problem — `System.Text.Json` falls back to reflection. In AOT, however, serialization of your custom types will fail unless you provide the metadata yourself.

The solution has two parts:

1. Create a source-generated `JsonSerializerContext` for your custom types
2. Register it with the driver before connecting

### Step 1: Define Your Custom Types

Suppose you have a custom module with its own command and event types:

[!code-csharp[Custom Types for AOT](../../code/core-concepts/CoreConceptsCustomModuleSamples.cs#CustomTypesforAOT)]

### Step 2: Create a Source-Generated Serializer Context

Add a `[JsonSerializable]` attribute for each of **your own types**: every `CommandParameters` subclass, every `CommandResult` subclass, and every event args type:

[!code-csharp[Source-Generated Context](../../code/core-concepts/CoreConceptsCustomModuleSamples.cs#Source-GeneratedContext)]

> **Note:** Do not register the library's envelope types (`CommandResponseMessage<T>`, `EventMessage<T>`). Their members are internal to the library, so a context in your assembly cannot generate working metadata for them; the transport reads the envelopes itself and asks the serializer only for your result and event args types. The [BIDI034](analyzers.md#bidi034) analyzer reports an envelope type named in a `[JsonSerializable]` attribute, and in a project with `PublishAot`, `IsAotCompatible`, `PublishTrimmed` or `IsTrimmable` set, [BIDI042](analyzers.md#bidi042) reports a type of your own that no attribute names.

### Step 3: Register the Context with the Driver

Call `RegisterTypeInfoResolver` **before** starting the driver:

[!code-csharp[Register and Connect](../../code/advanced/AotCompatibilitySamples.cs#RegisterandConnect)]

The library combines your resolver with its own using `JsonTypeInfoResolver.Combine()`, so both built-in and custom types are handled seamlessly.

## Multiple Custom Modules

If you have several custom modules, you can either include all types in a single `JsonSerializerContext`, or register multiple contexts separately:

[!code-csharp[Multiple Contexts](../../code/advanced/AotCompatibilitySamples.cs#MultipleCustomModulesOptionA)]

[!code-csharp[Multiple Contexts](../../code/advanced/AotCompatibilitySamples.cs#MultipleCustomModulesOptionARegistration)]

[!code-csharp[Multiple Contexts](../../code/advanced/AotCompatibilitySamples.cs#MultipleCustomModulesOptionBRegistration)]

Both approaches work. Option A produces a single source-generated context, which is slightly more efficient. Option B is better for independently packaged modules.

## Packaging AOT-Compatible Modules

When distributing a custom module as a NuGet package, include the source-generated context and register it in the module's constructor. The context can then be `internal`, and consumers have nothing to do for AOT:

[!code-csharp[Module Registers Context](../../code/advanced/AotCompatibilitySamples.cs#ModuleRegistersContext)]

Consumers construct the module before starting the driver:

[!code-csharp[Consumer Creates Module](../../code/advanced/AotCompatibilitySamples.cs#ConsumerCreatesModule)]

Several modules of one package can share a context, because registering the same one again has no effect. The constructor throws `InvalidOperationException` if the driver has already started, so document that the module must be created first.

## Troubleshooting

### Serialization fails at runtime in AOT

If types are not being serialized correctly:

- Ensure `RegisterTypeInfoResolver` is called **before** `StartAsync`. Registering once the
  transport has started connecting throws `InvalidOperationException` with the message "Cannot register a type
  info resolver after the transport has started connecting". The transport rebuilds its serializer options around each new resolver,
  so this is a lifecycle restriction rather than a frozen-options one.
- Verify that every custom `CommandParameters`, `CommandResult` and event args type is listed in your context; the library's envelope types (`CommandResponseMessage<T>`, `EventMessage<T>`) must **not** be.

### Types work in development but fail in AOT

This typically means reflection-based serialization was handling your types in development (JIT mode), masking the fact that they aren't in any source-generated context. Add `[JsonSerializable]` attributes for all custom types and register the context.

### Enums with a custom converter

Enums that use `EnumValueJsonConverter<T>` need nothing extra under AOT. The converter reads the
enum's public fields, which its trimming annotation on `T` preserves, and does not need the `T[]` array
type. Earlier versions of this guide recommended rooting that
array type from a static constructor on your context; that is no longer necessary, and the library no
longer does it either.

### Diagnostic events and logging produce nothing under AOT

The ILCompiler sets `EventSourceSupport` to `false` by default, so in a Native AOT application
`EventSource.IsEnabled()` is permanently false. The library's `WebDriverBiDiEventSource` emits nothing, no
`EventListener` is ever called, and the `WebDriverBiDi.Logging` bridge forwards no entries. Nothing throws
and nothing is written to say why, so it looks simply like an absence of events. The Web SDK (`Microsoft.NET.Sdk.Web`) sets it to `true` when the property is empty, so an ASP.NET Core application already has it; every other SDK needs the opt-in. Opt
back in:

```xml
<PropertyGroup>
  <PublishAot>true</PublishAot>
  <EventSourceSupport>true</EventSourceSupport>
</PropertyGroup>
```

See [Observability](observability.md) for the events this restores.

### Values in `AdditionalData` are not serialized through your context

`AdditionalData`, `CapabilityRequest.AdditionalCapabilities` and `Command.AdditionalCommandProperties` hold
`object?` values, so the serializer must look their runtime types up when the command is sent, rather than knowing
them from a generated contract. Under Native AOT, a type nothing has registered fails the send with
`WebDriverBiDiSerializationException` wrapping a `NotSupportedException` naming the type. The
[BIDI022](analyzers.md#available-analyzers) analyzer flags, in a project published with AOT or trimming, every write to these dictionaries
whose value is of a type that neither the library's own context nor one declared in the project covers.

The library's own context already registers the types these dictionaries usually hold: `string`, `bool`, `int`,
`long`, `uint`, `ulong`, `double`, `decimal`, `DateTime`, `object`, `List<object?>` and `Dictionary<string, object?>`.
It also covers the types the library's protocol types use, such as `List<string>`, `Dictionary<string, string>` and `JsonElement`.
Values of those types need nothing from you. A value of any other type — your own record, an enum, an array of a
custom type — needs a context that includes it, registered exactly as a custom module's types are:

[!code-csharp[AdditionalData Under AOT](../../code/advanced/AotCompatibilitySamples.cs#AdditionalDataUnderAot)]

Register it before `StartAsync`, exactly as a custom module's context is registered (see
[Step 3](#step-3-register-the-context-with-the-driver)). Registering the value's own type is enough; the transport
serializes the command envelope itself.

## Best Practices

1. **Always create a `JsonSerializerContext` for custom modules** — even if you don't target AOT today, this makes the module ready for native AOT and trimming. It does not speed up a JIT build: where reflection is available, the transport consults the reflection-based resolver first, and a registered context is used only where reflection is not.
2. **Register resolvers before starting** — `RegisterTypeInfoResolver` must be called before `StartAsync`. Attempting to register after connecting throws an exception.
3. **Register your payload types only** — your parameters, results and event args. The transport handles the response and event envelopes itself.
4. **Test in AOT mode** — publish your application with `dotnet publish -p:PublishAot=true` and verify end-to-end behavior.
5. **Ship contexts with packages** — if distributing modules as NuGet packages, include the serializer context and register it in each module's constructor.

## Next Steps

- [Custom Modules](custom-modules.md): Learn how to create custom modules
- [Architecture](../architecture.md): Understand the module and transport system
- [Error Handling](error-handling.md): Handle failures in custom modules
- [Performance Considerations](performance.md): Optimize command execution
