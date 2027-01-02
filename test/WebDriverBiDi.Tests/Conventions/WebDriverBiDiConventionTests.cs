namespace WebDriverBiDi.Conventions;

using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using WebDriverBiDi.TestUtilities;

// In this namespace the file-level using of System.Reflection would otherwise make the bare name
// 'Module' bind to System.Reflection.Module rather than to the library's protocol module base class.
using Module = WebDriverBiDi.Module;

/// <summary>
/// Enforces conventions that hold across the whole library and that no compiler check can express.
/// </summary>
/// <remarks>
/// <para>
/// The shape rules for list-typed properties on every type that can be serialized into a command
/// payload — the <see cref="CommandParameters"/> roots and the types their properties reach: lists
/// are never settable, optional lists are omitted while empty through an internal
/// <c>Serializable*</c> property, and the only nullable-settable lists are the ones for which the
/// protocol gives a present-but-empty array a meaning distinct from omission.
/// </para>
/// <para>
/// The declaration rules for module events: every observable event a module exposes carries an
/// <see cref="ObservableEventNameAttribute"/> naming the protocol event it corresponds to, and that
/// name agrees both with the event's own <see cref="ObservableEvent{T}.EventName"/> and with the
/// module it belongs to.
/// </para>
/// <para>
/// The serialization rule for enumerations: every enum in the library is a protocol enumeration, and declares
/// <see cref="JsonConverters.EnumValueJsonConverter{T}"/> for itself, unless it is one of the library's own
/// configuration or diagnostic enums, which never reach the wire. With that rule enforced, every member is
/// converted by the converter's own code, which its tests cover in full, so no test is written per enum value.
/// The wire name of each member is data the converter reads, and a test per value would only restate it; that
/// name is checked by reviewing it against the specification.
/// </para>
/// <para>
/// The serialization rule for floating-point values: every <see cref="double"/> that can be written into a command
/// payload is written through <see cref="JsonConverters.FixedDoubleJsonConverter"/>, so that an integer-valued
/// double keeps a decimal point on the wire and reads as a JSON float rather than a JSON integer.
/// </para>
/// <para>
/// The declaration rule for polymorphic types: every concrete subtype of a type that declares
/// <see cref="JsonDerivedTypeAttribute"/> or <see cref="JsonConverters.DiscriminatedDerivedTypeAttribute"/>
/// is declared on it, so that it can be written or read.
/// </para>
/// <para>
/// The construction rule: a public constructor stores each of its arguments in the property named after it.
/// </para>
/// <para>
/// The visibility rule for converters: a converter that a public type or member declares is public, so that a
/// consumer's own source-generated context can use it.
/// </para>
/// </remarks>
public class WebDriverBiDiConventionTests
{
    /// <summary>
    /// The optional lists that are deliberately nullable and settable. An entry belongs here only when the
    /// remote end steps in the WebDriver BiDi specification, or in the extension specification that owns the
    /// member, branch on the field's presence and build the resulting state from that field alone, so that
    /// sending <c>[]</c> means "none" and differs from omitting the field, which leaves the intercepted
    /// request or response, or the emulated value, as it was. Describe the behaviour in the property's XML
    /// remarks when adding an entry; describe it rather than quoting the specification, because the steps
    /// differ per command and a verbatim quotation drifts out of date.
    /// </summary>
    private static readonly HashSet<string> NullableSettableListAllowList =
    [
        "WebDriverBiDi.Network.ContinueRequestCommandParameters.Headers",
        "WebDriverBiDi.Network.ContinueRequestCommandParameters.Cookies",
        "WebDriverBiDi.Network.ContinueResponseCommandParameters.Headers",
        "WebDriverBiDi.Network.ContinueResponseCommandParameters.Cookies",
        "WebDriverBiDi.Network.ProvideResponseCommandParameters.Headers",
        "WebDriverBiDi.Network.ProvideResponseCommandParameters.Cookies",
        "WebDriverBiDi.UserAgentClientHints.ClientHintsMetadata.Brands",
        "WebDriverBiDi.UserAgentClientHints.ClientHintsMetadata.FullVersionList",
    ];

    /// <summary>
    /// The module commands whose <see cref="CommandParameters"/> argument may be omitted. A command belongs
    /// here exactly when its parameters type can be constructed with <c>new()</c> and offers no public static
    /// reset member, which is what
    /// <see cref="TestModuleCommandParametersAreOptionalExactlyWhenTheRuleAllows"/> verifies. The set is
    /// listed as well as derived because these commands are enumerated in the documentation, so a change
    /// here is a prompt to change the tables there too.
    /// </summary>
    private static readonly HashSet<string> OptionalParametersCommands =
    [
        "BrowserModule.CloseAsync",
        "BrowserModule.CreateUserContextAsync",
        "BrowserModule.GetClientWindowsAsync",
        "BrowserModule.GetUserContextsAsync",
        "BrowsingContextModule.GetTreeAsync",
        "FirefoxWebExtensionModule.ListExtensionsAsync",
        "ProfilerModule.IsActiveAsync",
        "ProfilerModule.StopAsync",
        "ScriptModule.GetRealmsAsync",
        "SessionModule.EndAsync",
        "SessionModule.NewSessionAsync",
        "SessionModule.StatusAsync",
        "StorageModule.DeleteCookiesAsync",
        "StorageModule.GetCookiesAsync",
    ];

    /// <summary>
    /// The enums that are never serialized, and so declare no JSON converter. They configure or describe the
    /// library itself rather than anything in the protocol. A new enum belongs here only when no command
    /// parameters, command result, event or other protocol type exposes it.
    /// </summary>
    private static readonly HashSet<string> NonProtocolEnums =
    [
        "WebDriverBiDi.EventObserverPriority",
        "WebDriverBiDi.Internal.EventDeliveryKind",
        "WebDriverBiDi.Protocol.Connection+ConnectionState",
        "WebDriverBiDi.Protocol.Transport+TransportPhase",
        "WebDriverBiDi.Protocol.TransportDisconnectReason",

        // The extension properties of these types keep the protocol's strings in additional data, not the enum.
        "WebDriverBiDi.Chromium.Network.CookiePriority",
        "WebDriverBiDi.Chromium.Network.CookieSourceScheme",
        "WebDriverBiDi.Firefox.BrowsingContext.BrowsingContextScope",

        // ScopeVariableJsonConverter reads it, from an object whose type may instead be that of a value.
        "WebDriverBiDi.Firefox.Debugging.ScopeVariableUnavailableReason",
        "WebDriverBiDi.JsonConverters.DiscriminatorPropertyMatchingBehavior",
        "WebDriverBiDi.JsonConverters.DiscriminatorPropertyMissingValueBehavior",
        "WebDriverBiDi.ObservableEventHandlerOptions",
        "WebDriverBiDi.Protocol.CommandCancellationReason",
        "WebDriverBiDi.Protocol.ConnectionKind",
        "WebDriverBiDi.Protocol.IncomingMessageKind",
        "WebDriverBiDi.Protocol.TransportErrorBehavior",
        "WebDriverBiDi.Protocol.TransportState",
        "WebDriverBiDi.Protocol.UnhandledErrorKind",
        "WebDriverBiDi.Protocol.WebSocketCloseInitiator",
        "WebDriverBiDi.WebDriverBiDiLogLevel",
    ];

    /// <summary>
    /// The received types whose members may still declare <see cref="JsonIgnoreCondition.WhenWritingNull"/>,
    /// because the library serializes them as well. The sweep below cannot see that for itself: a type reached
    /// only through an <see cref="object"/>-typed member is invisible to the walk that collects the sent types,
    /// which follows declared property types. <c>RegularExpressionValue</c> is reached exactly that way, as the
    /// value <c>LocalValue.RegExp</c> assigns to <c>LocalArgumentValue.Value</c>, so its condition genuinely
    /// omits the field from an outbound payload.
    /// </summary>
    private static readonly HashSet<string> WriteConditionAllowList =
    [
        "WebDriverBiDi.Script.RegularExpressionValue",
    ];

    private static readonly NullabilityInfoContext NullabilityContext = new();

    [Fact]
    public void TestListPropertiesAreNotSettableUnlessAllowListed()
    {
        List<string> offenders = [];
        foreach (PropertyInfo property in GetListProperties())
        {
            if (!NullableSettableListAllowList.Contains(Key(property)) && property.SetMethod is { IsPublic: true })
            {
                offenders.Add(Key(property));
            }
        }

        Assert.True(offenders.Count == 0, $"List properties on CommandParameters types must be read-only (required lists) or read-only with a Serializable* shim (optional lists); add the property to the allow list only if the specification distinguishes an empty array from an omitted field. Offenders: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void TestReadOnlyListPropertiesAreNonNullable()
    {
        List<string> offenders = [];
        foreach (PropertyInfo property in GetListProperties())
        {
            if (!NullableSettableListAllowList.Contains(Key(property)) && NullabilityContext.Create(property).ReadState != NullabilityState.NotNull)
            {
                offenders.Add(Key(property));
            }
        }

        // This test enforces the non-nullable annotation; initialization is enforced separately by the
        // compiler, which treats CS8618 (uninitialized non-nullable member) as an error in the library.
        Assert.True(offenders.Count == 0, $"Read-only list properties must be non-nullable and initialized. Offenders: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void TestOptionalReadOnlyListPropertiesHaveSerializableShim()
    {
        List<string> offenders = [];
        foreach (PropertyInfo property in GetListProperties())
        {
            if (NullableSettableListAllowList.Contains(Key(property)))
            {
                continue;
            }

            JsonIgnoreAttribute? ignore = property.GetCustomAttribute<JsonIgnoreAttribute>();
            if (ignore is null || ignore.Condition != JsonIgnoreCondition.Always)
            {
                // A required list: serialized directly, so it must carry the JSON property name itself.
                if (property.GetCustomAttribute<JsonPropertyNameAttribute>() is null)
                {
                    offenders.Add($"{Key(property)} (required list without [JsonPropertyName])");
                }

                continue;
            }

            // An optional list: the public property is ignored and an internal Serializable* property emits
            // null (omitting the field) while the list is empty.
            PropertyInfo? shim = property.DeclaringType!.GetProperty($"Serializable{property.Name}", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (shim is null)
            {
                offenders.Add($"{Key(property)} (no Serializable{property.Name} shim)");
                continue;
            }

            if (shim.GetCustomAttribute<JsonPropertyNameAttribute>() is null || shim.GetCustomAttribute<JsonIncludeAttribute>() is null)
            {
                offenders.Add($"{Key(property)} (shim missing [JsonPropertyName] or [JsonInclude])");
                continue;
            }

            JsonIgnoreAttribute? shimIgnore = shim.GetCustomAttribute<JsonIgnoreAttribute>();
            if (shimIgnore is null || shimIgnore.Condition != JsonIgnoreCondition.WhenWritingNull)
            {
                offenders.Add($"{Key(property)} (shim must use JsonIgnoreCondition.WhenWritingNull)");
            }
        }

        Assert.True(offenders.Count == 0, $"Optional read-only lists must be paired with an internal Serializable* property that omits the field while the list is empty. Offenders: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void TestAllowListedPropertiesAreNullableAndSettable()
    {
        Dictionary<string, PropertyInfo> listProperties = GetListProperties().ToDictionary(Key);
        List<string> offenders = [];
        foreach (string entry in NullableSettableListAllowList)
        {
            if (!listProperties.TryGetValue(entry, out PropertyInfo? property))
            {
                offenders.Add($"{entry} (no such list property; remove the stale allow list entry)");
                continue;
            }

            if (property.SetMethod is not { IsPublic: true })
            {
                offenders.Add($"{entry} (not settable; remove it from the allow list)");
            }

            if (NullabilityContext.Create(property).WriteState != NullabilityState.Nullable)
            {
                offenders.Add($"{entry} (not nullable)");
            }

            JsonIgnoreAttribute? ignore = property.GetCustomAttribute<JsonIgnoreAttribute>();
            if (property.GetCustomAttribute<JsonPropertyNameAttribute>() is null || ignore is null || ignore.Condition != JsonIgnoreCondition.WhenWritingNull)
            {
                offenders.Add($"{entry} (must carry [JsonPropertyName] and [JsonIgnore(Condition = WhenWritingNull)])");
            }
        }

        Assert.True(offenders.Count == 0, $"Allow-listed lists must be nullable, settable, and omitted only when null. Offenders: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void TestSweepFindsTheListsItIsMeantToGuard()
    {
        // The sweep walks a type graph, so a mistake in the walk would silently guard nothing and every
        // test above would pass vacuously. Assert that it still reaches a representative member of each
        // shape it is responsible for: a list on a parameters root, a list on an object nested inside
        // one, a list on a type reached only as a subclass of a discriminated-union base, a list on a
        // type an extension module nests two levels down, and a nullable-settable list.
        HashSet<string> found = [.. GetListProperties().Select(Key)];
        string[] expected =
        [
            "WebDriverBiDi.Network.AddInterceptCommandParameters.UrlPatterns",
            "WebDriverBiDi.Session.CapabilitiesRequest.FirstMatch",
            "WebDriverBiDi.Session.ManualProxyConfiguration.NoProxyAddresses",
            "WebDriverBiDi.Bluetooth.ScanRecord.UUIDs",
            "WebDriverBiDi.UserAgentClientHints.ClientHintsMetadata.Brands",
        ];
        foreach (string member in expected)
        {
            Assert.Contains(member, found);
        }
    }

    [Fact]
    public void TestModuleObservableEventsCarryMatchingObservableEventNameAttribute()
    {
        // The attribute is what the BIDI005, BIDI015, and BIDI027 analyzers read to know which
        // protocol event a property corresponds to, so an event that lacks it, or carries a name
        // that disagrees with the event itself, silently degrades those diagnostics rather than
        // failing anything. Nothing else checks it.
        List<string> offenders = [];
        foreach ((Module module, PropertyInfo property) in GetModuleObservableEventProperties())
        {
            string key = Key(property);
            ObservableEventNameAttribute? attribute = property.GetCustomAttribute<ObservableEventNameAttribute>();
            if (attribute is null)
            {
                offenders.Add($"{key} (no [ObservableEventName])");
                continue;
            }

            // The runtime name is the one the transport actually dispatches on, so the attribute is
            // only useful insofar as it agrees with it.
            object? observableEvent = property.GetValue(module);
            Assert.NotNull(observableEvent);
            string runtimeEventName = (string)observableEvent.GetType().GetProperty("EventName")!.GetValue(observableEvent)!;
            if (attribute.EventName != runtimeEventName)
            {
                offenders.Add($"{key} ([ObservableEventName(\"{attribute.EventName}\")] but EventName is \"{runtimeEventName}\")");
                continue;
            }

            // Every event name in the protocol is qualified by the module that raises it. The
            // module-name constants are public, so a copy-paste that builds one module's event name
            // from another module's constant compiles cleanly; this is what catches it.
            // An event registered by prefix stands for the whole module, and carries the module's name.
            string expectedPrefix = $"{module.ModuleName}.";
            if (runtimeEventName != module.ModuleName && !runtimeEventName.StartsWith(expectedPrefix, StringComparison.Ordinal))
            {
                offenders.Add($"{key} (\"{runtimeEventName}\" is not qualified by its own module, \"{module.ModuleName}\")");
            }
        }

        Assert.True(offenders.Count == 0, $"Observable events on modules must carry an [ObservableEventName] whose value matches the event's own EventName and is qualified by the declaring module. Offenders: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void TestEveryModuleObservableEventIsCoveredByExaminingAttributes()
    {
        // The sweep above reaches events through the driver's module properties and the list of browser-specific
        // modules, so a module in neither would be skipped silently and its events would go unchecked.
        // Comparing against the modules actually declared in the library closes that hole.
        HashSet<Type> sweptModuleTypes = [.. GetLibraryModules().Select(module => module.GetType())];
        List<string> unreachable = [];
        foreach (Type type in LibraryAssemblies.Types)
        {
            if (type.IsAbstract || !typeof(Module).IsAssignableFrom(type))
            {
                continue;
            }

            if (!sweptModuleTypes.Contains(type))
            {
                unreachable.Add(type.FullName!);
            }
        }

        Assert.True(unreachable.Count == 0, $"Every module in the library must be reachable from BiDiDriver, or be created by LibraryAssemblies.CreateBrowserSpecificModules, or its observable events escape the [ObservableEventName] sweep. Unreachable: {string.Join(", ", unreachable)}");
    }

    [Fact]
    public void TestModuleCommandParametersAreOptionalExactlyWhenTheRuleAllows()
    {
        // A module command may let its parameters object be omitted only where omitting it is unambiguous.
        // The type must be constructible with new(), so that a default instance can stand in for "no
        // options"; and it must expose no public static reset member, because for those commands the method
        // name alone would not say whether a value is being set or reset — SetSomeCondition() reads as
        // though a condition is being established, where
        // SetSomeCondition(SetSomeConditionCommandParameters.ResetSomeCondition) states the intent. Every
        // other command requires its parameters object. Nothing but review enforced this before.
        List<string> offenders = [];
        List<string> optionalCommands = [];
        int commandCount = 0;
        foreach ((Module module, MethodInfo method, ParameterInfo parameter) in GetModuleCommandMethods())
        {
            commandCount++;
            string key = $"{module.GetType().Name}.{method.Name}";
            Type parametersType = parameter.ParameterType;

            // The optional form is a nullable parameter defaulted to null, which the module turns into a
            // default instance with `commandParameters ?? new()`.
            bool isOptional = parameter.HasDefaultValue
                && parameter.DefaultValue is null
                && NullabilityContext.Create(parameter).WriteState == NullabilityState.Nullable;
            if (isOptional)
            {
                optionalCommands.Add(key);
            }

            // GetConstructor considers public instance constructors only, so a type whose parameterless
            // constructor is protected — as the base of a discriminated set of parameters types tends to
            // be — is correctly reported as not constructible here.
            bool isConstructible = !parametersType.IsAbstract && parametersType.GetConstructor(Type.EmptyTypes) is not null;
            bool hasResetMember = HasPublicStaticResetMember(parametersType);
            bool shouldBeOptional = isConstructible && !hasResetMember;
            if (isOptional == shouldBeOptional)
            {
                continue;
            }

            string reason = shouldBeOptional
                ? $"{parametersType.Name} is constructible and offers no reset member, so the parameters object should be optional"
                : hasResetMember
                    ? $"{parametersType.Name} offers a public static reset member, so the parameters object must be required"
                    : $"{parametersType.Name} cannot be constructed with new(), so the parameters object must be required";
            offenders.Add($"{key} ({reason})");
        }

        Assert.True(offenders.Count == 0, $"A module command must accept an optional parameters object exactly when its parameters type is constructible with new() and offers no public static reset member. Offenders: {string.Join(", ", offenders)}");

        // Guard against the sweep silently reaching nothing and passing vacuously.
        Assert.True(commandCount >= 95, $"Expected the sweep to reach every module command in the library, but it found only {commandCount}.");

        // The commands that take optional parameters are enumerated in the documentation (the tables in
        // docs/articles/advanced/api-design.md and docs/articles/core-concepts.md). Nothing else keeps those
        // tables honest, so changing the set here is deliberately a two-step edit.
        List<string> unexpected = [.. optionalCommands.Where(command => !OptionalParametersCommands.Contains(command)).OrderBy(command => command, StringComparer.Ordinal)];
        List<string> missing = [.. OptionalParametersCommands.Where(command => !optionalCommands.Contains(command)).OrderBy(command => command, StringComparer.Ordinal)];
        Assert.True(unexpected.Count == 0 && missing.Count == 0, $"The set of commands taking optional parameters changed. Update this list and the documented tables together. Newly optional: {string.Join(", ", unexpected)}. No longer optional: {string.Join(", ", missing)}.");
    }

    [Fact]
    public void TestEveryModuleCommandTakesATimeoutOverrideAndCancellationToken()
    {
        // Every module command ends with the same two optional arguments, so that any command can be
        // given a per-call timeout and can be canceled. BIDI004 and BIDI013 report call sites that omit
        // the token, which only makes sense while every command offers one. A command added without
        // them compiles and ships, and nothing else notices.
        List<string> offenders = [];
        int commandCount = 0;
        foreach ((Module module, MethodInfo method, ParameterInfo _) in GetModuleCommandMethods())
        {
            commandCount++;
            string name = $"{module.GetType().Name}.{method.Name}";
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != 3)
            {
                offenders.Add($"{name} takes {parameters.Length} parameters; expected the command parameters, a timeout override and a cancellation token");
                continue;
            }

            if (parameters[1].ParameterType != typeof(TimeSpan?) || parameters[1].Name != "timeoutOverride" || !parameters[1].IsOptional)
            {
                offenders.Add($"{name} second parameter is '{parameters[1].ParameterType.Name} {parameters[1].Name}' (optional: {parameters[1].IsOptional}); expected an optional 'TimeSpan? timeoutOverride'");
            }

            if (parameters[2].ParameterType != typeof(CancellationToken) || parameters[2].Name != "cancellationToken" || !parameters[2].IsOptional)
            {
                offenders.Add($"{name} third parameter is '{parameters[2].ParameterType.Name} {parameters[2].Name}' (optional: {parameters[2].IsOptional}); expected an optional 'CancellationToken cancellationToken'");
            }
        }

        // A floor rather than an inventory, so adding a command does not break it. It fails if the
        // reflection walk stops finding commands, which would otherwise let the check above pass by
        // sweeping nothing at all.
        Assert.True(commandCount >= 95, $"The command sweep found only {commandCount} module commands; the walk is broken.");
        Assert.True(offenders.Count == 0, $"Every module command must end with 'TimeSpan? timeoutOverride = null, CancellationToken cancellationToken = default'. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestEveryModuleCommandPassesItsArgumentsToTheDriver()
    {
        TimeSpan timeoutOverride = TimeSpan.FromSeconds(7);
        using CancellationTokenSource cancellationTokenSource = new();
        TestRecordingDriver driver = new();
        List<string> offenders = [];
        int commandCount = 0;
        foreach ((Module module, MethodInfo method, ParameterInfo parameter) in GetModuleCommandMethods(driver))
        {
            commandCount++;
            string name = $"{module.GetType().Name}.{method.Name}";

            // Only the identity of the parameters object matters, so it need not be a valid one.
            Type parametersType = LibraryAssemblies.Types.First(type => !type.IsAbstract && parameter.ParameterType.IsAssignableFrom(type));
            object commandParameters = RuntimeHelpers.GetUninitializedObject(parametersType);
            method.Invoke(module, [commandParameters, timeoutOverride, cancellationTokenSource.Token]);
            if (!ReferenceEquals(driver.LastCommandParameters, commandParameters))
            {
                offenders.Add($"{name} does not pass on its {parameter.Name}");
            }

            if (driver.LastCommandTimeout != timeoutOverride)
            {
                offenders.Add($"{name} does not pass on its timeoutOverride");
            }

            if (driver.LastCancellationToken != cancellationTokenSource.Token)
            {
                offenders.Add($"{name} does not pass on its cancellationToken");
            }
        }

        Assert.True(commandCount >= 95, $"The command sweep found only {commandCount} module commands; the walk is broken.");
        Assert.True(offenders.Count == 0, $"Every module command must pass its arguments to the driver. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestEveryModuleCommandDocumentsTheExceptionsACommandCanThrow()
    {
        // IntelliSense and the API reference show a command's exceptions only when its own XML documentation lists
        // them. The list is written once, in ModuleCommandExceptions.xml, and each command includes it; a command
        // added without the include compiles and ships with no exception contract, and nothing else notices. The
        // compiler expands the include into the documentation file, so that file is what is checked.
        Dictionary<string, XElement> membersByName = [];
        foreach (Assembly assembly in LibraryAssemblies.All)
        {
            string documentationPath = Path.ChangeExtension(assembly.Location, ".xml");
            Assert.True(File.Exists(documentationPath), $"The XML documentation file was not found at {documentationPath}.");
            foreach (XElement member in XDocument.Load(documentationPath).Descendants("member"))
            {
                membersByName[(string)member.Attribute("name")!] = member;
            }
        }

        string[] commandExceptions =
        [
            "T:System.ArgumentOutOfRangeException",
            "T:WebDriverBiDi.WebDriverBiDiCommandException",
            "T:WebDriverBiDi.WebDriverBiDiSerializationException",
            "T:WebDriverBiDi.WebDriverBiDiTimeoutException",
            "T:WebDriverBiDi.WebDriverBiDiConnectionException",
            "T:WebDriverBiDi.WebDriverBiDiException",
            "T:System.OperationCanceledException",
            "T:System.ObjectDisposedException",
        ];
        const string ArgumentNullException = "T:System.ArgumentNullException";

        List<string> offenders = [];
        int commandCount = 0;
        foreach ((Module module, MethodInfo method, ParameterInfo commandParameters) in GetModuleCommandMethods())
        {
            commandCount++;
            string name = $"{module.GetType().Name}.{method.Name}";
            string memberPrefix = $"M:{method.DeclaringType!.FullName}.{method.Name}(";
            XElement? member = membersByName.Where(pair => pair.Key.StartsWith(memberPrefix, StringComparison.Ordinal)).Select(pair => pair.Value).FirstOrDefault();
            if (member is null)
            {
                offenders.Add($"{name} has no XML documentation");
                continue;
            }

            HashSet<string> documented = [.. member.Elements("exception").Select(exception => (string)exception.Attribute("cref")!)];
            foreach (string missing in commandExceptions.Where(exception => !documented.Contains(exception)))
            {
                offenders.Add($"{name} does not document {missing}");
            }

            // A command whose parameters are optional substitutes default parameters for null, so it never throws
            // ArgumentNullException; one whose parameters are required does.
            if (commandParameters.IsOptional == documented.Contains(ArgumentNullException))
            {
                offenders.Add(commandParameters.IsOptional
                    ? $"{name} takes optional parameters but documents {ArgumentNullException}"
                    : $"{name} takes required parameters but does not document {ArgumentNullException}");
            }
        }

        Assert.True(commandCount >= 95, $"The command sweep found only {commandCount} module commands; the walk is broken.");
        Assert.True(offenders.Count == 0, $"Every module command must include the exceptions in ModuleCommandExceptions.xml. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestEveryCommandMethodNameIsQualifiedByItsOwnModule()
    {
        // A command's MethodName is the wire method, and the protocol spells it "<module>.<command>".
        // The module segment must be the module the parameters type belongs to: a copy-paste that
        // leaves the wrong prefix produces a command the remote end rejects, or worse, routes to a
        // different module's command, and no compiler check can see it.
        Dictionary<string, string> moduleNameByNamespace = [];
        foreach (Module module in GetLibraryModules())
        {
            moduleNameByNamespace[module.GetType().Namespace!] = module.ModuleName;
        }

        // The command belongs to a module of the specification, whose name this module cannot share.
        moduleNameByNamespace[typeof(Firefox.WebExtension.FirefoxWebExtensionModule).Namespace!] = WebExtension.WebExtensionModule.WebExtensionModuleName;

        List<string> offenders = [];
        int parametersTypeCount = 0;
        foreach (Type type in LibraryAssemblies.Types)
        {
            if (type.IsAbstract || !typeof(CommandParameters).IsAssignableFrom(type))
            {
                continue;
            }

            parametersTypeCount++;

            if (!moduleNameByNamespace.TryGetValue(type.Namespace ?? string.Empty, out string? expectedModuleName))
            {
                offenders.Add($"{type.FullName} is a CommandParameters type in a namespace that owns no module, so its method name cannot be checked");
                continue;
            }

            // The property is a constant expression on every parameters type, so it can be read
            // without running a constructor; several of them require arguments.
            string methodName = ((CommandParameters)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type)).MethodName;
            string[] segments = methodName.Split('.');
            if (segments.Length != 2 || segments[0].Length == 0 || segments[1].Length == 0)
            {
                offenders.Add($"{type.FullName} declares MethodName '{methodName}'; expected exactly '<module>.<command>'");
                continue;
            }

            if (segments[0] != expectedModuleName)
            {
                offenders.Add($"{type.FullName} declares MethodName '{methodName}', whose module segment is '{segments[0]}'; the module in its namespace is '{expectedModuleName}'");
            }
        }

        // A floor, for the same reason as the command sweep above.
        Assert.True(parametersTypeCount >= 105, $"The parameters-type sweep found only {parametersTypeCount} types; the walk is broken.");
        Assert.True(offenders.Count == 0, $"Every command's MethodName must be '<module>.<command>' with the module segment naming the module that owns it. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestEveryObservableEventPropertyIsNamedWithTheOnPrefix()
    {
        // Callers discover events by name, and every one of them reads "driver.<Module>.On<Event>".
        // The sweep covers the transport-level types as well as the modules, because Connection,
        // Transport and BiDiDriver expose observable events of their own on the same footing.
        List<string> offenders = [];
        int eventPropertyCount = 0;
        foreach ((Module module, PropertyInfo property) in GetModuleObservableEventProperties())
        {
            eventPropertyCount++;
            if (!IsOnPrefixed(property.Name))
            {
                offenders.Add($"{module.GetType().Name}.{property.Name}");
            }
        }

        foreach (Type type in new[] { typeof(WebDriverBiDi.Protocol.Connection), typeof(WebDriverBiDi.Protocol.Transport), typeof(BiDiDriver) })
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.PropertyType.IsGenericType &&
                    property.PropertyType.GetGenericTypeDefinition() == typeof(ObservableEvent<>))
                {
                    eventPropertyCount++;
                    if (!IsOnPrefixed(property.Name))
                    {
                        offenders.Add($"{type.Name}.{property.Name}");
                    }
                }
            }
        }

        // A floor, for the same reason as the sweeps above, over module events and transport-level ones.
        Assert.True(eventPropertyCount >= 45, $"The observable-event sweep found only {eventPropertyCount} properties; the walk is broken.");
        Assert.True(offenders.Count == 0, $"Every ObservableEvent<T> property must be named On<Event>. Offenders: {string.Join(", ", offenders)}");
    }

    [Fact]
    [Trait("Rule", "E-12")]
    public void TestReceivedTypesExposeNoMutableCollectionType()
    {
        // A received type hands the caller data the library deserialized. Exposing the concrete
        // List<>, Dictionary<,> or HashSet<> would let a caller mutate what the library parsed, and
        // would freeze the storage choice into the public API; the library projects them read-only
        // instead. The backing storage stays internal, so only public members are examined.
        HashSet<Type> mutableDefinitions = [typeof(List<>), typeof(Dictionary<,>), typeof(HashSet<>)];
        List<string> offenders = [];
        foreach (Type type in GetReceivedTypes())
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                Type propertyType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (propertyType.IsGenericType && mutableDefinitions.Contains(propertyType.GetGenericTypeDefinition()))
                {
                    offenders.Add($"{type.FullName}.{property.Name} is declared as {propertyType.Name}");
                }
            }
        }

        Assert.True(offenders.Count == 0, $"A received type must expose collections as read-only projections, not as List<>, Dictionary<,> or HashSet<>. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestReceivedTypesDeclareNoWriteOnlyIgnoreCondition()
    {
        // JsonIgnoreCondition.WhenWritingNull decides whether a member is written, so on a type the library
        // only ever reads it does nothing at all, while saying to a reader that the type is sent. The
        // optional members of received types are otherwise bare, so an attribute that changes nothing is a
        // copy from a sent type rather than a convention. This is the same rule
        // TestJsonIncludeIsUsedOnlyWhereNecessary enforces for the other attribute that can be inert.
        List<string> offenders = [];
        foreach (Type type in GetReceivedTypes())
        {
            // A constructed generic that still carries a type parameter has no full name, so it can match no
            // allow list entry; its members are examined here all the same, through the open type the walk
            // reached, exactly as they are for every other received type.
            if (type.FullName is string typeName && WriteConditionAllowList.Contains(typeName))
            {
                continue;
            }

            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (property.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.WhenWritingNull })
                {
                    offenders.Add(Key(property));
                }
            }
        }

        Assert.True(offenders.Count == 0, $"[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] governs serialization alone, so it is inert on a type the library never sends; remove it. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestWriteConditionAllowListedTypesAreReceivedAndStillDeclareIt()
    {
        // Keeps the exemption list honest, as the enum and list allow lists are kept: an entry that no longer
        // names a received type, or one whose members no longer declare the condition, exempts nothing and
        // must be removed rather than left to hide a member the rule above would otherwise catch.
        Dictionary<string, Type> receivedTypes = GetReceivedTypes()
            .Where(type => type.FullName is not null)
            .ToDictionary(type => type.FullName!);
        List<string> offenders = [];
        foreach (string name in WriteConditionAllowList.OrderBy(name => name, StringComparer.Ordinal))
        {
            if (!receivedTypes.TryGetValue(name, out Type? type))
            {
                offenders.Add($"{name} is not a received type; remove the stale allow list entry");
                continue;
            }

            bool declaresWriteCondition = type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Any(property => property.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.WhenWritingNull });
            if (!declaresWriteCondition)
            {
                offenders.Add($"{name} declares no member with JsonIgnoreCondition.WhenWritingNull; remove the stale allow list entry");
            }
        }

        Assert.True(offenders.Count == 0, $"Every allow list entry must name a received type that the library also serializes and that still declares the condition. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    private static bool IsOnPrefixed(string propertyName)
    {
        return propertyName.Length > 2 && propertyName.StartsWith("On", StringComparison.Ordinal) && char.IsUpper(propertyName[2]);
    }

    private static bool HasPublicStaticResetMember(Type parametersType)
    {
        // Inherited statics count: a derived parameters type whose reset helper lives on its base (as
        // SetGeolocationOverrideCoordinatesCommandParameters' does) is still a resettable command.
        const BindingFlags MemberFlags = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        bool onProperty = parametersType.GetProperties(MemberFlags).Any(member => member.Name.StartsWith("Reset", StringComparison.Ordinal));
        bool onField = parametersType.GetFields(MemberFlags).Any(member => member.Name.StartsWith("Reset", StringComparison.Ordinal));
        return onProperty || onField;
    }

    private static IEnumerable<ModuleCommandMethod> GetModuleCommandMethods(BiDiDriver? driver = null)
    {
        foreach (Module module in GetLibraryModules(driver))
        {
            foreach (MethodInfo method in module.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).OrderBy(method => method.Name, StringComparer.Ordinal))
            {
                // A module's command methods are exactly its public methods whose first parameter is the
                // command's parameters object; everything else it exposes is an observable event property.
                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length > 0 && typeof(CommandParameters).IsAssignableFrom(parameters[0].ParameterType))
                {
                    yield return new ModuleCommandMethod(module, method, parameters[0]);
                }
            }
        }
    }

    [Fact]
    public void TestJsonIncludeIsUsedOnlyWhereNecessary()
    {
        // Verifies that [JsonInclude] appears only where it changes what the serializer does.
        List<string> offenders = [];
        foreach (Type type in LibraryAssemblies.Types)
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (property.GetCustomAttribute<JsonIncludeAttribute>() is null)
                {
                    continue;
                }

                // A non-public member needs the attribute to be seen at all.
                MethodInfo? getter = property.GetMethod;
                MethodInfo? setter = property.SetMethod;
                bool isMemberNonPublic = (getter is null || !getter.IsPublic) && (setter is null || !setter.IsPublic);
                if (isMemberNonPublic)
                {
                    continue;
                }

                // A public member needs it only when one of its accessors is non-public. A get-only public
                // property has no setter to make accessible, so the attribute does nothing for it either.
                bool hasNonPublicAccessor = (getter is not null && !getter.IsPublic) || (setter is not null && !setter.IsPublic);
                if (!hasNonPublicAccessor)
                {
                    offenders.Add(Key(property));
                }
            }
        }

        Assert.True(offenders.Count == 0, $"[JsonInclude] is a no-op on a public member with public accessors and must be removed; keep it only on a non-public member or one with a non-public accessor. Offenders: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void TestDeserializedMembersWithNonPublicSettersDeclareJsonInclude()
    {
        // The serializer ignores a non-public setter unless the member carries [JsonInclude], so a wire member
        // without it is accepted and silently left at its default, as BrowsingContextInfo.Title once was.
        List<string> offenders = [];
        foreach (Type type in GetDeserializedTypes())
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (property.GetCustomAttribute<JsonPropertyNameAttribute>() is null
                    || property.SetMethod is not { IsPublic: false }
                    || property.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always })
                {
                    continue;
                }

                if (property.GetCustomAttribute<JsonIncludeAttribute>() is null)
                {
                    offenders.Add(Key(property));
                }
            }
        }

        Assert.True(offenders.Count == 0, $"A member the library deserializes that has a non-public setter must declare [JsonInclude], or the serializer never populates it. Offenders: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void TestConvertersDeclaredOnPublicTypesAndMembersArePublic()
    {
        // The source generator emits code in the consumer's assembly that constructs the converter. For one that
        // is not public it reports a warning and leaves the type out of the consumer's context instead.
        List<string> offenders = [];
        int converterCount = 0;
        foreach (Type type in LibraryAssemblies.Types.Where(type => IsLibraryType(type) && type.IsVisible))
        {
            foreach (MemberInfo member in type.GetMembers().Prepend(type))
            {
                if (member.GetCustomAttribute<JsonConverterAttribute>(inherit: false)?.ConverterType is Type converterType)
                {
                    converterCount++;
                    if (!converterType.IsVisible)
                    {
                        offenders.Add($"{type.FullName}{(member == type ? string.Empty : $".{member.Name}")} declares {converterType.Name}");
                    }
                }
            }
        }

        Assert.True(converterCount > 0, "The sweep found no converters, so it checked nothing.");
        Assert.True(offenders.Count == 0, $"A converter declared on a public type or member must be public, or a consumer's source-generated JsonSerializerContext cannot include the type. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestProtocolEnumsDeclareTheirEnumValueJsonConverter()
    {
        // The converter must be declared on the enum type itself, and for that same enum, so that every property,
        // collection element and dictionary value of the type is converted the same way without each use having to
        // ask for it. Enums outside the library's own namespaces, such as a polyfilled framework attribute enum on
        // older targets, are not the library's to govern.
        List<string> offenders = [];
        foreach (Type type in GetLibraryEnums())
        {
            if (NonProtocolEnums.Contains(type.FullName!))
            {
                continue;
            }

            Type expectedConverter = typeof(JsonConverters.EnumValueJsonConverter<>).MakeGenericType(type);
            JsonConverterAttribute? attribute = type.GetCustomAttribute<JsonConverterAttribute>();
            if (attribute is null)
            {
                offenders.Add($"{type.FullName} declares no [JsonConverter]");
            }
            else if (attribute.ConverterType != expectedConverter)
            {
                offenders.Add($"{type.FullName} declares [JsonConverter(typeof({attribute.ConverterType?.Name}))]; expected EnumValueJsonConverter<{type.Name}>");
            }
        }

        Assert.True(offenders.Count == 0, $"Every protocol enum must declare [JsonConverter(typeof(EnumValueJsonConverter<TEnum>))] for itself; an enum that is never serialized belongs in NonProtocolEnums. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestNonProtocolEnumsExistAndDeclareNoJsonConverter()
    {
        // Keeps the exemption list honest: an entry that no longer names an enum, or that names one which has since
        // gained a converter, and so is serialized after all, must be removed rather than left to exempt nothing.
        Dictionary<string, Type> libraryEnums = GetLibraryEnums().ToDictionary(type => type.FullName!);
        List<string> offenders = [];
        foreach (string name in NonProtocolEnums.OrderBy(name => name, StringComparer.Ordinal))
        {
            if (!libraryEnums.TryGetValue(name, out Type? type))
            {
                offenders.Add($"{name} is not an enum in the library");
            }
            else if (type.GetCustomAttribute<JsonConverterAttribute>() is not null)
            {
                offenders.Add($"{name} declares a [JsonConverter], so it is serialized and is not a non-protocol enum");
            }
        }

        Assert.True(offenders.Count == 0, $"Every NonProtocolEnums entry must name a library enum that declares no JSON converter. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestEveryConcreteSubtypeOfAPolymorphicTypeIsDeclaredOnIt()
    {
        // System.Text.Json refuses to serialize a runtime type its polymorphic base does not declare, and the
        // discriminated-union converter can never produce one, so an undeclared subtype fails only at run time.
        Type[] libraryTypes = [.. LibraryAssemblies.Types.Where(IsLibraryType)];
        List<string> offenders = [];
        int polymorphicTypeCount = 0;
        foreach (Type baseType in libraryTypes)
        {
            HashSet<Type> declared = [.. baseType.GetCustomAttributes<JsonDerivedTypeAttribute>().Select(attribute => attribute.DerivedType)];
            string attributeName = nameof(JsonDerivedTypeAttribute);
            if (declared.Count == 0)
            {
                declared = [.. baseType.GetCustomAttributes<JsonConverters.DiscriminatedDerivedTypeAttribute>().Select(attribute => attribute.DerivedType)];
                attributeName = nameof(JsonConverters.DiscriminatedDerivedTypeAttribute);

                // The fallback for an unrecognized discriminator is produced too, so it counts as declared.
                if (declared.Count > 0 && baseType.GetCustomAttribute<JsonConverters.DiscriminatedTypePropertyAttribute>()?.UnmatchedValueType is Type unmatchedValueType)
                {
                    declared.Add(unmatchedValueType);
                }
            }

            if (declared.Count == 0)
            {
                continue;
            }

            polymorphicTypeCount++;
            foreach (Type subtype in libraryTypes.Where(type => type != baseType && !type.IsAbstract && !type.IsInterface && baseType.IsAssignableFrom(type)))
            {
                if (!declared.Contains(subtype))
                {
                    offenders.Add($"{subtype.FullName} is not declared by [{attributeName.Replace("Attribute", string.Empty)}] on {baseType.FullName}");
                }
            }
        }

        Assert.True(polymorphicTypeCount > 0, "The sweep found no polymorphic types, so it guards nothing.");
        Assert.True(offenders.Count == 0, $"Every concrete subtype of a polymorphic type must be declared on it. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    private static bool IsLibraryType(Type type)
    {
        return type.Namespace is not null && (type.Namespace == "WebDriverBiDi" || type.Namespace.StartsWith("WebDriverBiDi.", StringComparison.Ordinal));
    }

    private static IEnumerable<Type> GetLibraryEnums()
    {
        return LibraryAssemblies.Types
            .Where(type => type.IsEnum && IsLibraryType(type));
    }

    private static string Key(PropertyInfo property)
    {
        return $"{property.DeclaringType!.FullName}.{property.Name}";
    }

    [Fact]
    [Trait("Rule", "E-12")]
    public void TestReceivedTypesHaveNoPublicSetters()
    {
        // Collect all types received from the remote end, and validate
        // no properties have public setters.
        List<string> offenders = [];
        foreach (Type type in GetReceivedTypes())
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                MethodInfo? setter = property.SetMethod;
                if (setter is null || !setter.IsPublic)
                {
                    continue;
                }

                // An init accessor is a public setter as far as reflection is concerned, but it can only be
                // used in an object initializer, so it does not let a caller mutate an object it was handed.
                bool isInitOnly = setter.ReturnParameter.GetRequiredCustomModifiers()
                    .Any(modifier => modifier.FullName == "System.Runtime.CompilerServices.IsExternalInit");
                if (isInitOnly)
                {
                    continue;
                }

                offenders.Add(Key(property));
            }
        }

        Assert.True(offenders.Count == 0, $"Types received from the remote end must not expose a public setter; use an internal or init accessor so the deserializer can populate the property without letting a caller mutate the object afterwards. Offenders: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void TestReceivedTypeSweepReachesNestedTypesAndExcludesSentTypes()
    {
        // The received-type rules hold for every type the remote end sends, not only for the command results and
        // event arguments at the root of a payload. A mistake in the walk would silently exempt the nested types,
        // and the rules would still pass, so assert that it reaches a representative of each shape: a type nested
        // in a command result, one nested in an event payload, one reached only through a read-only projection of
        // an internal backing list, a type reached through a nested object, and an event payload held in a private
        // field rather than a property, together with its derived types. A type that is also sent is
        // populated by the caller before it is sent, so it follows the sent-type rules instead and must be left out.
        HashSet<Type> receivedTypes = GetReceivedTypes();
        Type[] expected =
        [
            typeof(Network.Cookie),
            typeof(Network.RequestData),
            typeof(Network.ReadOnlyHeader),
            typeof(Session.ProxyConfigurationResult),
            typeof(Session.ManualProxyConfigurationResult),
            typeof(Session.UserPromptHandlerResult),
            typeof(BrowsingContext.BrowsingContextInfo),
            typeof(Script.NodeProperties),
            typeof(Script.StackTrace),
            typeof(Script.RealmInfo),
            typeof(Script.WindowRealmInfo),
            typeof(BrowsingContext.ContextCreatedEventData),
        ];
        foreach (Type type in expected)
        {
            Assert.Contains(type, receivedTypes);
        }

        Type[] sentAndReceived =
        [
            typeof(Network.BytesValue),
        ];
        foreach (Type type in sentAndReceived)
        {
            Assert.DoesNotContain(type, receivedTypes);
        }

        // A floor rather than an inventory, so adding a type does not break it. It fails if the walk stops
        // reaching nested types, which would otherwise let both received-type rules pass by sweeping only the roots.
        Assert.True(receivedTypes.Count >= 215, $"The received-type sweep found only {receivedTypes.Count} types; the walk is broken.");
    }

    /// <summary>
    /// Gets every type the remote end sends to the consumer that the received-type rules govern.
    /// </summary>
    /// <returns>The received types.</returns>
    /// <remarks>
    /// The walk starts at the command results and event arguments and follows every property the serializer can
    /// populate, public or not, since a nested received type is usually reached through an internal backing member
    /// behind a read-only public projection. It follows every instance field as well, since some event arguments
    /// hold their deserialized payload in a private field rather than a property (<c>RealmCreatedEventArgs</c> holds
    /// its <c>RealmInfo</c> that way). It follows the element types of collections, the assembly's subclasses
    /// of any type reached, since a member typed as a discriminated-union base carries a derived payload, and each
    /// type's library base type, since the rules examine the members a type declares. A type the walk also reaches
    /// from the command parameters is both sent and received; the caller populates it before it is sent, so it
    /// follows the sent-type rules and is left out here.
    /// </remarks>
    private static HashSet<Type> GetReceivedTypes()
    {
        HashSet<Type> receivedTypes = GetDeserializedTypes();
        receivedTypes.ExceptWith(GetSentTypes());
        return receivedTypes;
    }

    /// <summary>
    /// Gets every type the library deserializes from the remote end: the command results and event arguments, and
    /// every library type the walk described on <see cref="GetReceivedTypes"/> reaches from them, including the
    /// types that are also sent.
    /// </summary>
    /// <returns>The deserialized types.</returns>
    private static HashSet<Type> GetDeserializedTypes()
    {
        IReadOnlyList<Type> assemblyTypes = LibraryAssemblies.Types;
        Queue<Type> pending = new(assemblyTypes.Where(IsReceivedRootType));
        HashSet<Type> visited = [];
        while (pending.Count > 0)
        {
            Type type = pending.Dequeue();
            if (!visited.Add(type))
            {
                continue;
            }

            foreach (Type derived in assemblyTypes.Where(candidate => candidate != type && type.IsAssignableFrom(candidate)))
            {
                pending.Enqueue(derived);
            }

            if (type.BaseType is Type baseType && LibraryAssemblies.Declare(baseType))
            {
                pending.Enqueue(baseType);
            }

            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (Type reached in GetReachableTypes(property.PropertyType))
                {
                    pending.Enqueue(reached);
                }
            }

            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (Type reached in GetReachableTypes(field.FieldType))
                {
                    pending.Enqueue(reached);
                }
            }
        }

        return visited;
    }

    /// <summary>
    /// Determines whether a type is at the root of a payload the remote end sends to the consumer.
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> if the type is a command result or event arguments type.</returns>
    private static bool IsReceivedRootType(Type type)
    {
        if (!typeof(CommandResult).IsAssignableFrom(type) && !typeof(WebDriverBiDiEventArgs).IsAssignableFrom(type))
        {
            return false;
        }

        // Transport-level event arguments are raised by the library itself rather than deserialized from the
        // remote end, and callers construct them; they are outside the rule this test enforces.
        return type.Namespace != "WebDriverBiDi.Protocol";
    }

    /// <summary>
    /// Gets the module instances a <see cref="BiDiDriver"/> constructs, and one of each browser-specific module, which it
    /// does not. The driver is the only place the former can be taken from: constructing a second instance of a
    /// module against the same driver throws, because the module registers its event names with the driver as it
    /// is built.
    /// </summary>
    /// <param name="driver">The driver to take the modules from, or <see langword="null"/> to create one.</param>
    private static IEnumerable<Module> GetLibraryModules(BiDiDriver? driver = null)
    {
        driver ??= new();
        foreach (PropertyInfo property in typeof(BiDiDriver).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (typeof(Module).IsAssignableFrom(property.PropertyType) && property.GetValue(driver) is Module module)
            {
                yield return module;
            }
        }

        foreach (Module module in LibraryAssemblies.CreateBrowserSpecificModules(driver))
        {
            yield return module;
        }
    }

    private static IEnumerable<ModuleEventProperty> GetModuleObservableEventProperties()
    {
        foreach (Module module in GetLibraryModules())
        {
            // Inherited properties are swept deliberately. An ObservableEvent<T> declared on an
            // intermediate base class is still an event the module raises, and it must carry the
            // attribute like any other; restricting the sweep to declared properties would let it
            // escape. The hierarchy is flat today, so this widens nothing, but it stops the hole
            // from opening the moment a base module is introduced.
            Dictionary<string, PropertyInfo> mostDerivedByName = [];
            foreach (PropertyInfo property in module.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.PropertyType.IsGenericType || property.PropertyType.GetGenericTypeDefinition() != typeof(ObservableEvent<>))
                {
                    continue;
                }

                // Reflection reports a property shadowed by a "new" declaration once per declaring
                // type. Only the most derived one is the property the module actually exposes, so
                // keeping the others would report phantom offenders against hidden declarations.
                if (!mostDerivedByName.TryGetValue(property.Name, out PropertyInfo? existing) || existing.DeclaringType!.IsAssignableFrom(property.DeclaringType))
                {
                    mostDerivedByName[property.Name] = property;
                }
            }

            foreach (PropertyInfo property in mostDerivedByName.Values.OrderBy(eventProperty => eventProperty.Name, StringComparer.Ordinal))
            {
                yield return new ModuleEventProperty(module, property);
            }
        }
    }

    [Fact]
    public void TestSentDoublePropertiesAreWrittenWithFixedDoubleJsonConverter()
    {
        // System.Text.Json writes an integer-valued double without a decimal point, so 1.0 goes on the wire as
        // the JSON integer 1. FixedDoubleJsonConverter keeps the decimal point, and each property must declare it
        // itself: a converter on the property is the only way to reach the value, and nothing else fails when the
        // attribute is missing. A property that also needs sentinel handling cannot declare both converters, so the
        // three-argument SentinelNullJsonConverter naming FixedDoubleJsonConverter as its value converter satisfies
        // the rule as well.
        List<string> offenders = [];
        HashSet<string> found = [];
        foreach (PropertyInfo property in GetSerializedDoubleProperties(GetSentTypes()))
        {
            string key = Key(property);
            found.Add(key);
            Type? converterType = property.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType;
            if (!WritesThroughFixedDoubleJsonConverter(converterType))
            {
                string declared = converterType is null ? "no [JsonConverter]" : $"[JsonConverter(typeof({converterType.Name}))]";
                offenders.Add($"{key} ({declared})");
            }
        }

        // The sweep walks a type graph, so a mistake in the walk would silently guard nothing and this test would
        // pass vacuously. Assert that it still reaches a representative of each shape it is responsible for: a
        // property on a parameters root, one on an object nested inside a parameters type, one declared on a base
        // class reached only through its derived types, one on a type an extension module nests, and one written
        // through the sentinel converter.
        string[] expected =
        [
            "WebDriverBiDi.BrowsingContext.PrintCommandParameters.Scale",
            "WebDriverBiDi.BrowsingContext.PrintMarginParameters.Left",
            "WebDriverBiDi.Input.PointerAction.Pressure",
            "WebDriverBiDi.Emulation.GeolocationCoordinates.Latitude",
            "WebDriverBiDi.Bluetooth.SimulateAdvertisementScanEntry.Rssi",
            "WebDriverBiDi.BrowsingContext.SetViewportCommandParameters.DevicePixelRatio",
        ];
        foreach (string member in expected)
        {
            Assert.Contains(member, found);
        }

        // A floor rather than an inventory, so adding a property does not break it.
        Assert.True(found.Count >= 25, $"The double-property sweep found only {found.Count} properties; the walk is broken.");
        Assert.True(offenders.Count == 0, $"Every double property written into a command payload must declare [JsonConverter(typeof(FixedDoubleJsonConverter))], or SentinelNullJsonConverter<double, TSentinelChecker, FixedDoubleJsonConverter> where it also needs a sentinel. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestPublicConstructorsKeepEveryArgument()
    {
        // A test that constructs an object with the default value of an argument's type, such as zero or false,
        // passes even if the constructor drops the argument. This passes a value that is never the default to every
        // parameter of a simple type, and expects the property of the same name and type to hold it.
        int checkedParameterCount = 0;
        List<string> offenders = [];
        foreach (Type type in LibraryAssemblies.Types.Where(type => type.IsVisible && type.IsClass && !type.IsAbstract && !type.ContainsGenericParameters))
        {
            foreach (ConstructorInfo constructor in type.GetConstructors())
            {
                ParameterInfo[] parameters = constructor.GetParameters();
                object?[] arguments = parameters.Select(parameter => CreateDistinctiveValue(parameter.ParameterType)).ToArray();
                if (parameters.Length == 0 || arguments.All(argument => argument is null))
                {
                    continue;
                }

                object instance;
                try
                {
                    instance = constructor.Invoke(arguments);
                }
                catch (TargetInvocationException)
                {
                    // The constructor needs an argument this test cannot make, or restricts one of its values.
                    continue;
                }

                for (int i = 0; i < parameters.Length; i++)
                {
                    PropertyInfo? property = type.GetProperties().FirstOrDefault(candidate => string.Equals(candidate.Name, parameters[i].Name, StringComparison.OrdinalIgnoreCase) && candidate.PropertyType == parameters[i].ParameterType);
                    if (arguments[i] is null || property is null)
                    {
                        continue;
                    }

                    checkedParameterCount++;
                    object? value = property.GetValue(instance);
                    if (!Equals(arguments[i], value))
                    {
                        offenders.Add($"{type.FullName}.{property.Name} (expected {arguments[i]}, but was {value ?? "null"})");
                    }
                }
            }
        }

        // Guard against the sweep silently finding little.
        Assert.True(checkedParameterCount >= 150, $"Expected to check many constructor parameters, but checked {checkedParameterCount}.");
        Assert.True(offenders.Count == 0, $"Constructors must store their arguments. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TestSpecRangeAttributesAreWellFormed()
    {
        List<PropertyInfo> rangedProperties = GetSpecRangeProperties().ToList();

        // Guard against the sweep silently finding nothing (for example if the attribute were renamed
        // or every application removed): the library has many spec-ranged command-parameter properties.
        Assert.True(rangedProperties.Count >= 30, $"Expected the library to contain multiple [SpecRange]-decorated properties, but found {rangedProperties.Count}.");

        List<string> offenders = [];
        foreach (PropertyInfo property in rangedProperties)
        {
            SpecRangeAttribute attribute = property.GetCustomAttribute<SpecRangeAttribute>()!;
            string propertyName = $"{property.DeclaringType!.FullName}.{property.Name}";

            if (attribute.Minimum > attribute.Maximum)
            {
                offenders.Add($"{propertyName} (minimum {attribute.Minimum} is greater than maximum {attribute.Maximum})");
            }

            // With either bound exclusive, a minimum equal to the maximum would describe an empty range.
            if ((attribute.MaximumExclusive || attribute.MinimumExclusive) && attribute.Minimum == attribute.Maximum)
            {
                offenders.Add($"{propertyName} (minimum {attribute.Minimum} equals the maximum {attribute.Maximum} with an exclusive bound, describing an empty range)");
            }

            // A reset sentinel is by definition a value outside the specification range; if it fell
            // inside the range it would be indistinguishable from an ordinary valid value. A value
            // equal to an exclusive bound is outside the range, so it is a legal sentinel.
            bool sentinelAboveLowerBound = attribute.MinimumExclusive ? attribute.SentinelValue > attribute.Minimum : attribute.SentinelValue >= attribute.Minimum;
            bool sentinelBelowUpperBound = attribute.MaximumExclusive ? attribute.SentinelValue < attribute.Maximum : attribute.SentinelValue <= attribute.Maximum;
            if (attribute.HasSentinel && sentinelAboveLowerBound && sentinelBelowUpperBound)
            {
                offenders.Add($"{propertyName} (sentinel {attribute.SentinelValue} is inside the valid range [{attribute.Minimum}, {attribute.Maximum}])");
            }
        }

        Assert.True(offenders.Count == 0, $"[SpecRange] attributes must declare a valid range with the minimum no greater than the maximum, and any sentinel must fall outside that range. Offenders: {string.Join(", ", offenders)}");
    }

    /// <summary>
    /// A remote value that holds one value converts to it implicitly.
    /// </summary>
    [Fact]
    public void TestRemoteValuesHoldingOneValueConvertToItImplicitly()
    {
        List<Type> remoteValueTypes = [.. LibraryAssemblies.Types.Where(type => type.BaseType is { IsGenericType: true } baseType && baseType.GetGenericTypeDefinition() == typeof(Script.ValueHoldingRemoteValue<>))];
        Assert.NotEmpty(remoteValueTypes);

        IEnumerable<string> typesWithoutConversion = remoteValueTypes
            .Where(type => !type.GetMethods(BindingFlags.Public | BindingFlags.Static).Any(method =>
                method.Name == "op_Implicit" && method.ReturnType == type.BaseType!.GetGenericArguments()[0]))
            .Select(type => type.Name);

        Assert.Empty(typesWithoutConversion);
    }

    /// <summary>
    /// Gets every <see cref="double"/> or nullable <see cref="double"/> property that the serializer writes, declared on
    /// any of the given types or on any of their base types in the library.
    /// </summary>
    /// <param name="types">The types whose properties to examine.</param>
    /// <returns>The serialized double properties, each reported once, by the type that declares it.</returns>
    /// <remarks>
    /// Base types are walked because the rule examines the properties a type declares, and a property declared on a
    /// base class that no member is typed as (such as <c>PointerAction</c>, whose pressure and angle members every
    /// pointer action inherits) would otherwise never be examined.
    /// </remarks>
    private static IEnumerable<PropertyInfo> GetSerializedDoubleProperties(IEnumerable<Type> types)
    {
        const BindingFlags MemberFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        HashSet<Type> visited = [];
        foreach (Type type in types)
        {
            for (Type? current = type; current is not null && LibraryAssemblies.Declare(current) && visited.Add(current); current = current.BaseType)
            {
                foreach (PropertyInfo property in current.GetProperties(MemberFlags))
                {
                    Type propertyType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                    if (propertyType == typeof(double) && IsSerialized(property))
                    {
                        yield return property;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Determines whether the serializer writes a property: a public property that is not always ignored, or a
    /// non-public one that opts in with <see cref="JsonIncludeAttribute"/>.
    /// </summary>
    /// <param name="property">The property to examine.</param>
    /// <returns><see langword="true"/> if the property is written; otherwise, <see langword="false"/>.</returns>
    private static bool IsSerialized(PropertyInfo property)
    {
        if (property.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always })
        {
            return false;
        }

        return property.GetMethod is { IsPublic: true } || property.GetCustomAttribute<JsonIncludeAttribute>() is not null;
    }

    /// <summary>
    /// Determines whether a converter declared on a double property writes the property's values through
    /// <see cref="JsonConverters.FixedDoubleJsonConverter"/>.
    /// </summary>
    /// <param name="converterType">The declared converter type, or <see langword="null"/> if none is declared.</param>
    /// <returns><see langword="true"/> if values are written through the fixed-double converter; otherwise, <see langword="false"/>.</returns>
    private static bool WritesThroughFixedDoubleJsonConverter(Type? converterType)
    {
        if (converterType == typeof(JsonConverters.FixedDoubleJsonConverter))
        {
            return true;
        }

        return converterType is { IsGenericType: true }
            && converterType.GetGenericTypeDefinition() == typeof(JsonConverters.SentinelNullJsonConverter<,,>)
            && converterType.GetGenericArguments()[2] == typeof(JsonConverters.FixedDoubleJsonConverter);
    }

    private static IEnumerable<PropertyInfo> GetSpecRangeProperties()
    {
        foreach (Type type in LibraryAssemblies.Types)
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (property.GetCustomAttribute<SpecRangeAttribute>() is not null)
                {
                    yield return property;
                }
            }
        }
    }

    private static IEnumerable<PropertyInfo> GetListProperties()
    {
        foreach (Type type in GetSentTypes())
        {
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                Type propertyType = property.PropertyType;
                if (propertyType == typeof(string) || !typeof(IEnumerable).IsAssignableFrom(propertyType) || typeof(IDictionary).IsAssignableFrom(propertyType))
                {
                    continue;
                }

                if (propertyType == typeof(byte[]))
                {
                    // The CDDL has no byte-array production: a byte sequence travels as base64 text, so a
                    // byte[] member is always a decoded projection of a string (BytesValue.ValueAsByteArray)
                    // rather than a JSON array these shape rules govern.
                    continue;
                }

                yield return property;
            }
        }
    }

    /// <summary>
    /// Every type that can be serialized into a command payload: the <see cref="CommandParameters"/> roots
    /// and, transitively, the library types their properties reach.
    /// </summary>
    /// <remarks>
    /// The list-shape rules are keyed to the CDDL of the member being serialized, not to the type that
    /// happens to declare it, so a rule enforced only on the roots leaves nested types such as
    /// <c>CapabilitiesRequest</c>, <c>ScanRecord</c> and <c>ClientHintsMetadata</c> unchecked in both
    /// directions: neither a list that should be read-only nor one that should stay nullable-settable is
    /// caught by anything. Reachability follows the declared property type, the element type of a
    /// collection property, and the assembly's subclasses of any type reached, since a member typed as a
    /// discriminated-union base (<c>CapabilityRequest.Proxy</c>, for instance) is what carries the derived
    /// payload on the wire.
    /// </remarks>
    /// <returns>The types serialized as part of a command payload.</returns>
    private static IEnumerable<Type> GetSentTypes()
    {
        IReadOnlyList<Type> assemblyTypes = LibraryAssemblies.Types;
        Queue<Type> pending = new(assemblyTypes.Where(typeof(CommandParameters).IsAssignableFrom));
        HashSet<Type> visited = [];
        while (pending.Count > 0)
        {
            Type type = pending.Dequeue();
            if (!visited.Add(type))
            {
                continue;
            }

            yield return type;

            foreach (Type derived in assemblyTypes.Where(candidate => candidate != type && type.IsAssignableFrom(candidate)))
            {
                pending.Enqueue(derived);
            }

            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (Type reached in GetReachableTypes(property.PropertyType))
                {
                    pending.Enqueue(reached);
                }
            }
        }
    }

    private static IEnumerable<Type> GetReachableTypes(Type type)
    {
        // Unwrap Nullable<T> and the element type of any generic collection, so that List<ArgumentValue>
        // reaches ArgumentValue. Only the library's own composite types are followed: primitives, enums,
        // strings and framework types declare nothing this suite has an opinion about.
        Type candidate = Nullable.GetUnderlyingType(type) ?? type;
        if (candidate.IsArray)
        {
            candidate = candidate.GetElementType()!;
        }
        else if (candidate.IsGenericType && typeof(IEnumerable).IsAssignableFrom(candidate))
        {
            foreach (Type argument in candidate.GetGenericArguments())
            {
                foreach (Type reached in GetReachableTypes(argument))
                {
                    yield return reached;
                }
            }

            yield break;
        }

        if (LibraryAssemblies.Declare(candidate) && !candidate.IsEnum && !candidate.IsPrimitive)
        {
            yield return candidate;
        }
    }

    private sealed record ModuleCommandMethod(Module Module, MethodInfo Method, ParameterInfo Parameter);

    private sealed record ModuleEventProperty(Module Module, PropertyInfo Property);

    /// <summary>
    /// Creates a value of a simple type that is not the type's default value.
    /// </summary>
    /// <param name="type">The type of the value.</param>
    /// <returns>The value, or <see langword="null"/> if the type is not a simple one.</returns>
    private static object? CreateDistinctiveValue(Type type)
    {
        Type valueType = Nullable.GetUnderlyingType(type) ?? type;
        if (valueType == typeof(string))
        {
            return "distinctiveValue";
        }

        if (valueType == typeof(bool))
        {
            return true;
        }

        if (valueType.IsEnum)
        {
            return Enum.GetValues(valueType).Cast<object>().Last();
        }

        return valueType.IsPrimitive ? Convert.ChangeType(7, valueType, CultureInfo.InvariantCulture) : null;
    }
}
