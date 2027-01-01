# Roslyn Analyzers

WebDriverBiDi.NET includes optional Roslyn analyzers that catch common usage errors at compile time. The analyzers run in your IDE and during build, helping you avoid pitfalls before they cause runtime failures.

## Installation

The analyzers are distributed in a separate NuGet package. Add it to your project:

```bash
dotnet add package WebDriverBiDi.Analyzers
```

The analyzer package is marked as a development dependency, so `dotnet add package` writes `PrivateAssets="all"` for you and the analyzer does not flow to consumers of your own package. A hand-written `<PackageReference>` gets neither that attribute nor the assets filter, so write both when pinning an exact version (see [Pinning an exact version](../getting-started.md#pinning-an-exact-version) for why to pin at all):

```xml
<PackageReference Include="WebDriverBiDi.Analyzers" Version="0.0.72">
  <PrivateAssets>all</PrivateAssets>
  <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
</PackageReference>
```

### Minimum SDK

The package ships builds of the analyzers for multiple Roslyn versions (under `analyzers/dotnet/roslyn<version>/cs`), and your compiler automatically loads the highest build at or below its own Roslyn version. The lowest build targets Roslyn 5.0, which ships with the .NET 10.0 SDK (and the corresponding Visual Studio 2026 / VS Code C# tooling). Any SDK from .NET 10.0 onward — including newer SDKs used to target `net10.0` or `net11.0` — loads a matching build and runs the analyzers. Toolchains older than the .NET 10.0 SDK, including Visual Studio 2022, match no build and silently skip the analyzers (`CS9057` if they see a newer-only build); upgrade the SDK or IDE to enable them.

## Available Analyzers

When an analyzer fires, your IDE will show a diagnostic with a suggestion or code fix where applicable. The following analyzers are available:

| ID | Severity | When It Fires |
|----|----------|----------------|
| **BIDI001** | Error | `RegisterModule()` called on the driver after `StartAsync()`. A driver serves one session, so a registration after `StopAsync()` is reported too. The started state is tracked through `if`/`else`, `switch` and `try`/`catch`/`finally`, through the conditional (`?:`) and `switch` expressions, through the `&&`, `||`, `??` and `??=` operators (whose right operand may not be evaluated), and through `for`, `foreach` and `while` loops, whose body may run zero times: a registration is reported only when the driver is started on every path that reaches it, so one in a `catch` after a `StartAsync()` in the `try` (which may have failed and rolled the driver back), one in a `switch` section other than the one that started the driver, one after a start that appears in only one arm of a conditional expression, or one after a loop whose body started the driver, is not reported (a `do`/`while` body runs at least once). Only a call on the driver variable itself counts: a same-named method on something reached through the driver (`driver.Custom.RegisterModule(...)`) belongs to that object, not to the driver. An `if (driver.IsStarted)` or `if (!driver.IsStarted)` test, or the same test written as a comparison with `true` or `false` or as an `is` or `is not` pattern against one, settles the driver's state inside each arm, so a call in the arm the guard protects is judged against that state rather than against the state before the test; the same test settles the arms of a conditional expression, the right operand of `&&` and `||`, a `catch` filter's block, and the code after a loop whose condition it is (see [Known Limitations](#known-limitations)); any other condition that reads the driver's `IsStarted`, such as a compound condition, stops the tracking of that driver, because it may establish either state. Assigning to the variable replaces the tracked state: a newly constructed driver counts as not started, and a driver that comes from anywhere else stops being tracked. A driver declared by a classic `await using (BiDiDriver driver = ...)` statement is tracked like a local. A driver this method hands to other code that could stop or start it (passed as an argument, returned, stored, aliased, placed in a collection, used as the receiver of an extension method or property (the members of a C# 14 `extension` block included) or of a method that a type derived from the driver declares itself, or whose `StartAsync` or `StopAsync` is taken as a method group), or that a nested function starts, stops or rebinds, is not tracked at all, as for BIDI009 (see [Known Limitations](#known-limitations)); passing it to a module's constructor, as `driver.RegisterModule(new CustomModule(driver))` does, is not such a hand-off. Nor is a driver constructed with a `Transport` tracked, because connecting that transport directly starts it |
| **BIDI002** | Error | Custom event registered (via `RegisterEvent()` or `RegisterEventPrefix()` on the driver) after `StartAsync()`; not reported after a `StopAsync()`, and tracked through branches, switches, try statements and loops, and left untracked after a hand-off, as BIDI001 is, including its `IsStarted` guard, with the same restriction to calls on the driver itself. Adding observers with `AddObserver()` is not reported: observers may be added to an observable event at any time, including while the driver is running |
| **BIDI003** | Error | `RegisterTypeInfoResolver()` called on the driver after `StartAsync()`; not reported after a `StopAsync()`, and tracked through branches, switches, try statements and loops, and left untracked after a hand-off, as BIDI001 is, including its `IsStarted` guard, with the same restriction to calls on the driver itself |
| **BIDI004** | Info | A module command, or `driver.ExecuteCommandAsync()`, that declares a `CancellationToken` parameter is called without one; suggests passing it. Every command of every module counts, including a command of your own module, so long as its name ends in `Async` and the method takes a token or one of its overloads takes the call's arguments and a token (an overload that takes a token with different arguments does not count, since no token can be added to the call as written). The driver's own lifecycle members are not commands and are left alone, and the long-running operations BIDI013 reports (`NavigateAsync`, `PrintAsync`, `ReloadAsync`, `StartAsync`, `WaitForCapturedTasksAsync`, `WaitForCapturedTasksCompleteAsync`) are reported there at Warning instead, never by both |
| **BIDI005** | Warning | A local subscription to an event — `AddObserver`, `AddDataCollector`, or `Subscribe` on a `ToObservable()` sequence, each of which needs the same remote subscription — whose event name is not included in a subscription sent from the same method, whether as `Session.SubscribeAsync(...)` or as the driver's `ExecuteCommandAsync(...)` given a `SubscribeCommandParameters` (the two send the same command). Either call may be made through a conditional access: `driver?.Log.OnEntryAdded.AddObserver(...)`, `driver.Log.OnEntryAdded?.AddObserver(...)`, `driver?.Session.SubscribeAsync(...)` and `session?.SubscribeAsync(...)` are read as their unconditional forms are. Both the list constructor (`new SubscribeCommandParameters(["a", "b"])`) and the constructor that takes one or more event names (`new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName, "b")`) are recognized; string literals, constants and `EventName` property accesses all resolve. When any part of the subscription cannot be read at the call site — the parameters object held in a variable, parameters typed as `CommandParameters` or of a type of your own, an events list held in a variable, a spread element such as `[..events]`, a non-constant array element, or an object initializer that adds to `Events` — the subscribed set is unknowable and no warning is reported, because reporting from an incomplete set would accuse code that does subscribe. Only a driver the method creates and keeps to itself is judged: a local initialized with `new`, or a `new` driver in the event access itself, that is not passed to other code. A driver received as a parameter, held in a field, returned by a call, passed to a helper, or assigned to the variable later may be subscribed in code the method cannot see, such as a test fixture's set-up method, so no warning is reported for it. Nor is one for a driver of your own type that overrides `StartAsync`, or whose source, or that of a module it exposes, mentions a subscription; for a driver given to the constructor of a module of your own whose source does; or, in either case, where that source cannot be read. The same holds for a driver whose session module is handed on, as in `await SubscribeAsync(driver.Session)` or `await SubscribeAsync(driver.GetModule<SessionModule>("session"))`, directly or through a `SessionModule` local that is itself passed, returned or stored, or that receives an extension method of your own (`driver.Session.SubscribeToLogAsync()`), because the code it reaches can subscribe through it, and for a driver whose `Session.SubscribeAsync` or `ExecuteCommandAsync` method is handed on or kept as a delegate; handing on any other module does not count. When the method creates more than one driver, a subscription counts only for the driver it is sent through (`first.Session.SubscribeAsync(...)` does not satisfy an observer on `second`); a subscription that cannot be tied to one of those drivers — sent through a `SessionModule` held in a local, through another name for a driver, or through a driver the method did not create — counts for all of them. Expression-bodied members are analyzed like block-bodied ones |
| **BIDI006** | Warning | Event subscription handle not disposed. The handle is whatever `AddObserver` (an `EventObserver`), `AddDataCollector` (an `EventDataCollector`), or `Subscribe` on a `ToObservable()` sequence (an `ObservableEventSubscription`) returns. A `using` declaration, a classic `using (handle) { ... }` statement, an `await using` over the handle's `ConfigureAwait(...)` result, `handle.Dispose()`, `handle?.Dispose()`, `DisposeAsync()`, `Unobserve()`, `RemoveObserver(observer.Id)`, returning the handle (by a lambda or an expression-bodied local function too), storing it, placing it in an anonymous object, calling a method on it that neither the library nor the framework declares (a consumer's extension method such as `handle.DisposeWith(bag)`), reading a consumer's extension property on it, yielding or naming it in a query (`select handle`, `let kept = handle`), and handing on its `Id` (stored in a variable, a field or a collection, passed, or returned) all count as handling it, including when the handle reaches the return or the assignment through parentheses, a cast, the null-forgiving operator, a conditional or `switch` expression, a tuple, `as` or `??`. A handle given another name or type, by `as` (`IDisposable d = handle as IDisposable;`, `(handle as IDisposable)?.Dispose()`), `??` or a pattern that declares a variable (`handle is IDisposable d`), counts as handed on. A disposal call counts through the same wrappers (`handle!.Dispose()`, `((IDisposable)handle).Dispose()`), and so does a disposal method group handed to code that will call it: passed (`cancellationToken.Register(handle.Dispose)`), returned, stored in a field or subscribed to an event, or kept in a local that is used afterwards. A delegate merely kept in a local does not. A local handle's disposal is looked for only in the block that declares it (for a handle declared under a label, the block that holds the labeled statement), so two handles of the same name declared in sibling blocks are judged separately |
| **BIDI007** | Warning | Blocking operation in an event handler, or in the filter of an `AddDataCollector` call (the library runs that filter synchronously on the dispatching thread, and it takes no handler options, so its message recommends moving the work to where the collected data is read rather than `RunHandlerAsynchronously`): `Thread.Sleep`/`Join`, `Task.Wait`, `.Result` on a `Task<T>` or `ValueTask<T>`, and `GetAwaiter().GetResult()`. The synchronization primitives BIDI016 lists (`lock`, `Monitor.Enter`/`TryEnter`, `SemaphoreSlim.Wait`, `ManualResetEventSlim.Wait`, `CountdownEvent.Wait`, `WaitHandle.WaitOne`, `SynchronizationContext.Send`, `Task.WaitAll`/`WaitAny`) are reported here as well, since they block the dispatching thread. Only an inline `async` handler is excepted, because there they are BIDI016's; a handler passed as a method group or through a local is covered here whether or not it is `async`. A method-group handler declared in another file (a partial-class part, a base class, a static helper) is walked too; its blocking operations are then reported at the handler argument of the `AddObserver` call rather than inside the other file, once for each operation name however often the handler repeats it. A handler registered several times in a file has each problem reported once. A partial method is walked through its implementing declaration. A handler held in a local initialized with a lambda or anonymous method (`Action<EntryAddedEventArgs> handler = e => ...;`) is walked as that lambda, unless the local is assigned again or passed by `ref` or `out`, in which case the handler it holds is unknown and nothing is reported. A wait given an explicit timeout of zero (`semaphore.Wait(0)`, `handle.WaitOne(TimeSpan.Zero)`, `Monitor.TryEnter(gate, 0)`, `task.Wait(0)`, `thread.Join(0)`, or a `TimeSpan` made only from zeros, such as `TimeSpan.FromSeconds(0)`) returns at once and is not reported; a wait with no timeout argument is, and so is `Thread.Sleep(0)`. `Monitor.TryEnter(gate)` is the exception: that overload takes no timeout because it never waits, so it is not reported either. `RunHandlerAsynchronously` suppresses the diagnostic only where the work actually runs off the dispatching thread: anywhere in an `Action<T>` handler, which is queued whole, and after an `await` that every path through an `async` lambda or `async` method group runs first; blocking work an `async` handler can reach without having awaited is still reported (see [BIDI007](#bidi007) for which `await`s count). A non-`async` `Task`-returning handler is still reported (with a message saying the option cannot help), because the option detaches the returned `Task` rather than moving where the handler starts |
| **BIDI008** | Warning | Unsafe cast of `EvaluateResult`; suggests pattern matching or `TryAs<T>()`. `As<T>()` is not reported: like a cast it fails when the result is the other type, but it throws a `WebDriverBiDiException` naming the actual result type rather than an `InvalidCastException`. An `as` conversion is always reported: the exemptions below apply to the cast form only, since `as` yields `null` rather than throwing and the rule points at the conversion regardless of how the result is guarded. A cast is not reported when it cannot fail: inside a `try` whose `catch` covers `InvalidCastException`, or guarded by the discriminator (`result.ResultType == EvaluateResultType.Success`) or a type test (`result is EvaluateResultSuccess`, or a pattern such as `result is { ResultType: EvaluateResultType.Success }`) in the enclosing `if`, `while` or `for` loop, conditional expression, `&&`, `||`, `switch` section or `switch` expression arm (by a label or pattern that selects the type, by a `when` clause, which guards the section's statements or the arm's expression but not itself, or by an earlier label or arm that takes every result of the other type), or an early-exit guard (`if (result.ResultType != EvaluateResultType.Success) return;`) earlier in the block, the `switch` section or the top-level program. A test that rules out the other type counts as well as one that establishes this one, since a result is always one of the two. A guard counts only while the operand keeps the value it tested: a cast is reported when the operand is assigned, or passed as a `ref` or `out` argument, between the guard and the cast. A guard around or before a lambda holds inside it only for a local or a parameter that is never assigned again, and one around or before a local function does not hold inside it |
| **BIDI009** | Error | Module command (a method of a module whose name ends in `Async` and that returns a `Task<T>` whose `T` is a `CommandResult`) or `driver.ExecuteCommandAsync()` called before `StartAsync()`, or after `StopAsync()`. A driver handed to something else that could start it is not tracked (see [Known Limitations](#known-limitations)), whether the mention is bare or wrapped in parentheses, a cast, the null-forgiving operator or a conditional expression (`StartHelperAsync((IBiDiDriverLifecycleManager)driver)`). So is a driver on which a method that a type derived from the driver declares itself is called, such as a `ConnectAsync` helper that calls `StartAsync` inside; an override of a library method is still recognized as that method. A driver of such a type whose constructor calls `StartAsync`, directly or through its own members, is not tracked either. Passing the driver to a module's constructor, as `driver.RegisterModule(new CustomModule(driver))` does, is not such a hand-off. A driver declared by a classic `await using (BiDiDriver driver = ...)` statement is tracked like a local. The started state is tracked through `if`/`else`, `switch`, `try`/`catch`/`finally`, the conditional (`?:`) and `switch` expressions, the `&&`, `||`, `??` and `??=` operators, and `for`/`foreach`/`while`/`do` loops, and a command is reported only when the driver is not started on any path that reaches it. An `if (driver.IsStarted)` test settles the driver's state inside each arm, as it does for BIDI001 |
| **BIDI010** | Error | Async module command, `driver.ExecuteCommandAsync()`, one of the driver's own lifecycle operations (`StartAsync`, `StopAsync`, `DisposeAsync`), or any asynchronous operation the library declares on a `Transport`, a `Connection`, an `EventObserver<T>` or an `EventDataCollector<T>` (connect, disconnect, send, the waits for captured tasks, and disposal) not awaited (fire-and-forget), including one made through a null-conditional receiver (`driver?.Session.StatusAsync();`). A module is any type deriving from `Module`, whatever it is named. On a type derived from one of those four, an override of a library operation is judged and the deriving type's own asynchronous methods are not. A call in an expression tree (`Expression<Action<...>>`, as a mocking library takes) describes the call without making it, and is not reported |
| **BIDI012** | Info | `DisposeAsync()` called without `StopAsync()` first, including the implicit disposal of `await using var driver = ...` (in a block or as a top-level statement) and `await using (driver) { ... }`, either also with `ConfigureAwait` (`await using (driver.ConfigureAwait(false))`), and a null-conditional `driver?.DisposeAsync()`; suggests calling `StopAsync`. The driver is a `BiDiDriver`, a type derived from it, or an `IBiDiDriverLifecycleManager`; a type that only implements `IBiDiModuleHost` has no `StopAsync()` and is not reported. It may be a local or a field accessed through `this.`, and the `StopAsync()` is matched by the same name, also when it is written with the null-forgiving operator (`this.driver!.StopAsync()`), a null-conditional access (`driver?.StopAsync()`), parentheses or a cast (`((IBiDiDriverLifecycleManager)driver).StopAsync()`). The statements of a `switch` section count as a scope of their own, so a `StopAsync()` written next to the disposal there is seen. A `DisposeAsync()` inside a lambda, an anonymous method or a local function is judged by that function's own body: a `StopAsync()` written outside it says nothing about when the function runs, so it does not count. When the same method also sets a `TransportErrorBehavior` to `Collect`, BIDI043 is reported instead |
| **BIDI013** | Warning | Long-running operation (`NavigateAsync`, `PrintAsync`, `ReloadAsync`, `StartAsync`, `WaitForCapturedTasksAsync`, `WaitForCapturedTasksCompleteAsync`) called without `CancellationToken` |
| **BIDI014** | Warning | Parameterless constructor used for a command with a command-level reset property (i.e., a `public static Reset*` property, declared on the class or inherited from a base class, that returns the constructed `CommandParameters` type — this covers `SetGeolocationOverrideCoordinatesCommandParameters`, whose reset helper lives on `SetGeolocationOverrideCommandParameters`); suggests using `.Reset*`. A subclass of such a type is not reported, since the base's reset property does not return it. Does not apply to property-level sentinel classes such as `SetViewportCommandParameters`, whose `Reset*` members return unrelated types. Assigning a property, whether directly, through the null-forgiving operator, parentheses, a cast or a conditional expression (`parameters!.TimeZone = "UTC"`, `(flag ? parameters : other).TimeZone = "UTC"`), through a conditional access (`parameters?.TimeZone = "UTC"`, `parameters?.BrowsingContextIds.Add(id)`), under another name a pattern or a `ref` local gives the object (`parameters is { } alias`, `ref var alias = ref parameters`), or through an indexer (`parameters.AdditionalData["vendor:key"] = value`), calling a method on the object or on one of its members (in a lambda too), assigning a member by deconstruction or inside a larger expression, handing on a member that is neither a value nor a string (`Fill(parameters.BrowsingContextIds)`, `ids.ForEach(parameters.BrowsingContextIds.Add)`), handing it to a method outside the library, returning it (by a lambda or an expression-bodied local function too), storing it in a field, placing it in a collection, a tuple or an anonymous object, or assigning it to another variable all count as configuring it, because the code that receives it may configure it; only passing it to the library command that sends it does not. |
| **BIDI015** | Warning | String literal used for event name instead of `ObservableEvent.EventName`, in either `SubscribeCommandParameters` constructor form, with the events in an array, a collection expression or a collection initializer, and with the parameters built inline or into a local first (each construction reported once, and only where the driver is already declared). The receiver is resolved from the expression the call roots in, which must be a bare identifier — a local, a parameter, or a field or property of the enclosing type written without `this.` — or a `this.`-qualified member; a driver reached through another object, as in `fixture.Driver.Session.SubscribeAsync(...)`, is not matched and nothing is reported. Expression-bodied members are analyzed like block-bodied ones |
| **BIDI016** | Warning | Deadlock-prone synchronization in an `async` event handler: `lock`, `Monitor.Enter`/`TryEnter`, `SemaphoreSlim.Wait`, `ManualResetEventSlim.Wait`, `CountdownEvent.Wait`, `WaitHandle.WaitOne` (which covers `Mutex`, `Semaphore`, `ManualResetEvent` and `AutoResetEvent`), `SynchronizationContext.Send`, `Task.WaitAll`/`WaitAny`. A wait given an explicit timeout of zero returns at once and is not reported, as for BIDI007, and `Monitor.TryEnter(gate)` — the overload with no timeout, which takes the lock or returns at once — is not reported at all. Blocking calls such as `.Result` and `.Wait()` are BIDI007. `RunHandlerAsynchronously` suppresses the diagnostic only for what runs after an `await` that every path through the handler runs first (see [BIDI007](#bidi007)): the library runs a `Func<T, Task>` handler on the dispatching thread up to its first `await` whatever the option says, so a primitive the handler can reach without having awaited is still reported, with a message saying so. An `Action<T>` handler is queued whole, so nothing in it is reported |
| **BIDI017** | Warning | Adding to a nullable list property without `??= new List<T>()`. Only a property the calling code can assign is reported, since the suggested `??=` assigns it: a get-only list on a received type (such as `BrowsingContextInfo.Children`), or a property whose setter is init-only or not accessible, is not. Nor is a list already known to exist: where the compiler's nullable analysis proves it non-null (after `??=`, an assignment of a new list, or a null check), or, with nullable analysis off, where an earlier statement of an enclosing block in the same function assigns it with `??=`, or a new list or the result of a call, directly or in the object initializer of the variable that holds it, or fails when there is none (`parameters.Headers.Clear()`, `ArgumentNullException.ThrowIfNull(parameters.Headers)`), or where the null test of an `if` statement or of a `while` or `for` loop guards the call, assigns the list when there is none, or leaves before the call. An assignment counts through a `using`, `lock` or `try` statement, or a `switch` every section of which makes it. A null test compares the list, or a member read from it, with `null` or a constant, matches it against a type or a pattern, or negates such a test (`!(parameters.Headers is null)`, `parameters?.Headers != null`, `parameters.Headers?.Count > 0`). With nullable analysis on, a null-forgiving operator (`parameters.Headers!.Add(header)`) is taken at its word |
| **BIDI020** | Error | `WaitForCapturedTasksAsync()` or `WaitForCapturedTasksCompleteAsync()` called without a prior `StartCapturingTasks()` in the same method. The session is tracked per local observer through `if`/`else`, `switch`, `try`/`catch`/`finally` and `for`/`foreach`/`while`/`do` loops, and a wait is reported only when no path that reaches it can have opened a session, so a `StopCapturingTasks()` in a `catch` that rethrows does not condemn the wait after the `try`. Assigning to the variable replaces the tracked observer: one assigned a fresh `AddObserver` result has no session, so a wait on it before a start is reported, while one assigned from anywhere else (a method that may have started a session, or a `??=` that may not rebind at all) is treated as possibly capturing and is not. Once the code reads `IsCapturing`, what it does next may depend on the answer, so the rule stops tracking that observer |
| **BIDI021** | Warning | `StartCapturingTasks()` called but no read method (`WaitForCapturedTasksAsync`, `WaitForCapturedTasksCompleteAsync`, `GetCapturedTasks`) follows in the same method. A read inside a lambda or local function in that method (one handed to `Task.Run`, say) counts as a read, wherever the lambda is written |
| **BIDI022** | Warning | In a project published with native AOT or trimming (`PublishAot`, `IsAotCompatible`, `PublishTrimmed` or `IsTrimmable`), writing a value into one of the library's extension-data dictionaries — any property marked `[JsonExtensionData]`, which is `AdditionalData` on a command parameters or payload type, `CapabilityRequest.AdditionalCapabilities`, and `Command.AdditionalCommandProperties` — via `Add`, `TryAdd`, indexer assignment (`=` or `??=`), or the object-initializer spellings `AdditionalData = { ["key"] = value }` and `AdditionalData = { { "key", value } }`. The values are serialized by their runtime type, which needs metadata from a registered context. A null value is not reported, and neither is one whose compile-time type a known context covers: the library's own (`string`, `bool`, `int`, `long`, `uint`, `ulong`, `double`, `decimal`, `DateTime`, a nullable of one of those, `List<object?>`, `Dictionary<string, object?>`, and the types its protocol types use, such as `List<string>`, `JsonElement` and `Header`), or one declared in the project, directly or through a type it names. A conditional or `switch` expression with no type of its own is judged by each value it chooses from, and a cast to `object` by its operand. Any other value typed `object` may hold anything and is reported. For any other type, declare a context that names it and register it via `BiDiDriver.RegisterTypeInfoResolver`; the rule does not check that a context is registered |
| **BIDI023** | Warning | Module command (e.g., `NavigateAsync`, `EvaluateAsync`, or `ExecuteCommandAsync`, on any type deriving from `Module` whatever it is named) called inside an `AddObserver` event handler without `RunHandlerAsynchronously`, or inside the filter of an `AddDataCollector` call, which runs on the dispatching thread and has no such option. The driver's command pipeline dispatches events synchronously by default; calling a module command from within the handler can deadlock or produce unexpected behavior. As with BIDI007, the option only suppresses the diagnostic for an `Action<T>` handler, an `async` lambda, or an `async` method group; a non-`async` `Task`-returning handler is still reported, a method-group handler declared in another file is walked and reported at the `AddObserver` handler argument, and a partial method or a handler held in a local initialized with a lambda is walked as BIDI007 walks it. Handlers of `OnLogMessage` and `OnEventHandlerErrorOccurred`, which are delivered in the background, are not reported |
| **BIDI024** | Error | `StartAsync()` called a second time on the same driver, even after `StopAsync()`. A driver serves one session, so the second call throws `WebDriverBiDiConnectionException`. Tracked per local variable within a method, constructor, or top-level program, through branches, switches, try statements and loops, and left untracked after a hand-off, as BIDI001 is, including its `IsStarted` guard; assigning a newly constructed driver to the variable returns it to the not-started state. A driver used after its disposal is reported by BIDI029 alone |
| **BIDI025** | Warning | An `async void` method is passed as an `AddObserver` handler. It binds to the `Action<T>` overload (not `Func<T, Task>`), so it runs fire-and-forget: exceptions thrown after its first `await` are unobserved async-void faults that can crash the process, and the observer is considered complete before the handler's async work finishes. An `async` lambda or `async Task` method group binds to `Func<T, Task>` and is not reported. A handler held in an `Action<T>` local initialized with an `async` lambda (`Action<EntryAddedEventArgs> handler = async e => ...;`) binds to `Action<T>` just the same and is reported under the local's name, unless the local is assigned again or passed by `ref` or `out`. A handler written in parentheses or under a cast is judged as the handler inside |
| **BIDI026** | Error | An explicit `ExecuteCommandAsync<T>` type argument disagrees with the command's result type (e.g., `ExecuteCommandAsync<WrongResult>(new StatusCommandParameters())`). The generic `CommandParameters<T>` overload no longer applies, so the call binds to the non-generic `CommandParameters` overload, compiles, and then throws `WebDriverBiDiException` at runtime because the response cannot be converted to `T`. A matching or base type argument, or an inferred one, is not reported. Neither is a type argument derived from the result type (e.g., `ExecuteCommandAsync<EvaluateResultSuccess>` for a command whose result type is `EvaluateResult`): the call succeeds when the response is of that type and throws only when it is not. Skipped when either type is or names a type parameter (`T`, `Envelope<T>`), and for an `ExecuteCommandAsync` of your own `IBiDiModuleHost` implementation, which may answer with any result; an override on a type derived from `BiDiDriver` is judged |
| **BIDI027** | Error | `RegisterEvent()` called with a built-in protocol event name (e.g., `RegisterEvent<T>("log.entryAdded", …)`). Modules register those names in their constructors, so `RegisterEvent` throws `ArgumentException` at runtime. The built-in names are read from the library's `[ObservableEventName]` attributes. Only a compile-time-constant name argument is checked; observe a built-in event through its `ObservableEvent` property instead |
| **BIDI028** | Warning | A compile-time-constant value assigned to a command-parameter property is outside the WebDriver BiDi specification range declared by `[SpecRange]` (e.g., `new ImageFormat("image/png") { Quality = 1.5 }`, where `Quality` is `[0.0, 1.0]`). The range is read from the property's `[SpecRange]` attribute; a bound may be open (`±∞`), an upper bound may be exclusive (the specification's CDDL `...` operator — e.g., `GeolocationCoordinates.Heading` is `[0.0, 360.0)`, so a constant `360.0` is flagged), and a lower bound may be exclusive too (the CDDL `.gt` control — e.g., `SetViewportCommandParameters.DevicePixelRatio` is `(0.0, ∞)`, so a constant `0.0` is flagged). The library does not validate the range at runtime, so a conforming remote end rejects the value. A property's declared reset sentinel (such as `-1`) is treated as valid, and runtime or dynamic (non-constant) values are never flagged. Only property assignments are checked (`format.Quality = 1.5`, `format?.Quality = 1.5`, or an object-initializer member), not constructor arguments: `new GeolocationCoordinates(90.5, 0.0)` is not flagged, while `Latitude = 90.5` is |
| **BIDI029** | Error | A driver member that throws once the driver is disposed (`StartAsync`, `ExecuteCommandAsync`, `RegisterEvent`, `RegisterEventPrefix`, `RegisterModule`, `GetModule`, `RegisterTypeInfoResolver`, or any module command whose name ends in `Async`) is called after `DisposeAsync()`, including a `DisposeAsync()` made through a cast (`await ((IAsyncDisposable)driver).DisposeAsync()`) and the implicit disposal of `await using (driver) { ... }` or `await using (driver = ...) { ... }`, or of an `await using` declaration over an existing driver (`await using var resource = driver.ConfigureAwait(false);`) at the end of its block. Disposal is terminal: the driver cannot be restarted. `StopAsync()` and a second `DisposeAsync()` are not reported, because neither throws on a disposed driver, and neither is reaching an observable event through a module property. Tracked per local variable, through `if`/`else`, `switch`, `try`/`catch`/`finally`, the conditional (`?:`) and `switch` expressions, the `&&`, `||`, `??` and `??=` operators (whose right operand may not be evaluated), and `for`/`foreach`/`while` loops (whose body may run zero times), and reported only when the driver is disposed on every path that reaches the use; reassigning the variable, a deconstruction among the ways, clears the state. Only the library's own members are judged: a consumer's `IBiDiModuleHost` implementation, or a derived driver the method constructs that overrides the member, need not reach the library's guard |
| **BIDI030** | Warning | `StartCapturingTasks()` called on an `EventObserver` whose capture session is already active, which throws `WebDriverBiDiException`. The companion of BIDI020. A `StopCapturingTasks()` or a disposal, the end of a `using` statement over the observer included, ends the session; so may a `WaitForCapturedTasksAsync` or `WaitForCapturedTasksCompleteAsync`, which ends it when it collects its full batch, so a start after any of them, or in a `catch` whose `try` makes one, is never reported, and neither is an observer that a nested function waits on. The session is tracked through `if`/`else`, `switch`, `try`/`catch`/`finally` and `for`/`foreach`/`while`/`do` loops, and a start is reported only when a session is active on every path that reaches it. Assigning to the variable replaces the tracked observer, whose session is unknown, so a start after the assignment is not reported. Nor is one after the code has read `IsCapturing` |
| **BIDI031** | Info | The handle returned by `AddObserver`, `AddDataCollector`, or `Subscribe` on a `ToObservable()` sequence is discarded (the call is a bare expression statement, on its receiver directly or through a conditional access), leaving nothing with which to remove the subscription: `Dispose()` is the handle's member, an observer also accepts `Unobserve()`, and `RemoveObserver` needs an observer's `Id`. Reported at `Info` because a subscription intended to last the life of the driver is a legitimate design; an explicit discard (`_ = ...`) is never reported |
| **BIDI032** | Warning | An observer is added to `Connection.OnDataReceived` (through `AddObserver`, `AddDataCollector`, or `Subscribe` on its `ToObservable()`) on a local or parameter that the same method also passes to a `Transport` constructor. The event admits one observer, which the transport claims, so the call throws at runtime whichever comes first. An observer released before the transport is constructed (by the end of its `using`, or a `Dispose`, `DisposeAsync` or `Unobserve` on the variable holding it or on the call itself, or a `RemoveObserver(observer.Id)`, also made in a lambda or local function that runs before then), one handed to other code or kept where the rule does not follow it (a tuple, a collection, a pattern variable), one added after the variable holding the transport is disposed, one on a path exclusive of the construction (the other branch of an `if`, another `switch` section, the other arm of a conditional or `switch` expression, another `catch`, or either side of a `return` or `throw` that ends the first, or of a `break` that takes it out of a loop or `switch` holding both), and a connection variable the method reassigns are not reported. A connection no transport in the method wraps is not reported, because observing the event is valid on a connection driven on its own |
| **BIDI033** | Error | An entry with a constant name is written to one of the library's extension-data dictionaries (`AdditionalData`, `AdditionalCapabilities`, `Command.AdditionalCommandProperties`) — by indexer, `Add`, `TryAdd` (the key read by parameter, so named arguments in any order are understood), or an object initializer — and the name is one the owning object already serializes, so sending it throws `WebDriverBiDiSerializationException`. The names come from the owner's static type: a public property, or one marked `[JsonInclude]`, that is not always ignored (an override of an ignored property, such as the library's `MethodName`, is ignored too, and a property whose override is ignored is not written), under its `[JsonPropertyName]` or its own name. A `Command` writes only `id`, `method` and `params`, whatever properties a subclass declares. The dictionary may be written through parentheses, the null-forgiving operator, a conditional access, or the implicit `this`. A name written only by a derived type, or through a member internal to the library (such as the shim that omits an empty optional list), is not seen |
| **BIDI034** | Warning | A `[JsonSerializable]` attribute names one of the library's protocol envelope types (`CommandResponseMessage<T>`, `EventMessage<T>`, `ErrorResponseMessage`, or `Message`). Their members are internal to the library, so a serializer context in your assembly cannot generate working metadata for them, and the transport never asks for it |
| **BIDI035** | Error | The parameterless `EventInfo<T>.ToEventArgs<TEventArgs>()` is called with a `TEventArgs` other than `T`, including a base or derived type, which always throws `WebDriverBiDiException`. A type that is or names a type parameter (`T`, `Envelope<T>`), on either side, is not judged |
| **BIDI036** | Warning | A constant connection string that is not an absolute `ws://` or `wss://` URL is passed to `StartAsync` (called directly or through a conditional access, `driver?.StartAsync(...)`) on a `BiDiDriver` constructed in the same method without a `Transport` (or constructed in the call itself), so the default WebSocket connection rejects it with `ArgumentException`. A driver of a derived type, one given a transport, or a local that is reassigned or passed by reference is not judged |
| **BIDI037** | Warning | A property of a `CommandResult` or `WebDriverBiDiEventArgs` type carries `[JsonPropertyName]`, but the property or its setter is not public and it is not marked `[JsonInclude]`, so deserialization never assigns it and it keeps its default value. A property with no setter, a public one that a constructor parameter of the same name fills (for a property of an abstract type, also a parameter of a type in the same project that derives from it), one the serializer adds to rather than assigns (`[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]` on the property, or on its type for a property that holds a list or another object), or one on a type with its own `[JsonConverter]` is not judged. A partial property is reported once, on the part that carries `[JsonPropertyName]` |
| **BIDI038** | Error | A capture member of an `EventObserver<T>` (`StartCapturingTasks`, `WaitForCapturedTasksAsync`, `WaitForCapturedTasksCompleteAsync`, `GetCapturedTasks`) is called after the observer has been disposed, by `Dispose()`, `DisposeAsync()` or the implicit disposal of `using (observer) { ... }` or of a `using` declaration over the observer at the end of its block, and throws `ObjectDisposedException`. `Unobserve()`, `StopCapturingTasks()` and a second disposal are not reported, because none of them throws on a disposed observer. Tracked per local variable through the same branches, loops and handlers as BIDI029, and reported only when the observer is disposed on every path that reaches the use |
| **BIDI039** | Error | `GetCollectedEventData()` is called on an `EventDataCollector<T>` after the collector has been disposed, by `Dispose()`, `DisposeAsync()` or the implicit disposal of an `await using`, and throws `ObjectDisposedException`. The companion of BIDI038 for the handle `AddDataCollector` returns. `ToString()` and a second disposal are not reported, because neither throws on a disposed collector, and neither is the `Events` property, which is not a call and whose sequence ends rather than throwing. Tracked per local variable through the same branches, loops and handlers as BIDI029, and reported only when the collector is disposed on every path that reaches the use |
| **BIDI040** | Error | A `Transport` member that throws once the transport is disposed (`ConnectAsync`, `SendCommandAsync` or `RegisterTypeInfoResolver`), or a `Connection` member that does (`StartAsync` or `SendDataAsync`), is called after `DisposeAsync()`, including the implicit disposal of an `await using`. The companion of BIDI029 for the transport and connection a driver is built on; it shares that rule's walk, and judges only a call on the variable itself that binds to the library's own member, not an override |
| **BIDI041** | Warning | A `BiDiDriver`, `Transport` or `Connection` (or a type derived from one) is created with `new` into a local, at its declaration or by a later assignment (`driver = new BiDiDriver(...)`), that is never disposed: no `await using` declaration or statement (over the local itself or its `ConfigureAwait(...)` result), no `DisposeAsync()` call, no `DisposeAsync` method group passed, returned, stored in a field, subscribed to an event, or kept in a local that is used afterwards, and not returned (by a lambda or an expression-bodied local function too), stored, placed in a tuple or an anonymous object, given another name or type by `as`, `??` or a pattern that declares a variable, passed on, or given to a method that neither the library nor the framework declares, such as a derived driver's own `CloseAsync()` or a consumer's extension method. Reading a consumer's extension property, or a property of a derived type that returns a task, counts the same way. Passing a driver to a module's constructor, as `driver.RegisterModule(new CustomModule(driver))` does, is not passing it on, since a module does not dispose the driver. These types implement only `IAsyncDisposable`, which CA2000 does not consider |
| **BIDI042** | Warning | In a project published with native AOT or trimming (`PublishAot`, `IsAotCompatible`, `PublishTrimmed` or `IsTrimmable`), a type the project declares that the transport must serialize — a concrete `CommandParameters` type, the result type it names through `CommandParameters<TResult>`, or the payload type a module registers with `RegisterObservableEvent`, `RegisterObservableEventPrefix`, `RegisterEvent` or `RegisterEventPrefix` (an open generic one, which no attribute can name, aside) — is named by no `[JsonSerializable]` attribute in the project and reachable from none that is. A type a registered type reaches needs no attribute of its own, since the generated context gives it metadata too: an array's element type, a type argument, a type named by `[JsonDerivedType]`, or, for one of the project's types, the type of a property (an inherited one included), of a public or `[JsonInclude]` field, of the elements of a collection it derives from, or of a parameter of the constructor the serializer uses. Reported when the compilation ends, so it appears in a build rather than as you type. The inverse of BIDI034 |
| **BIDI043** | Warning | The shape BIDI012 reports, in a method that also assigns the library's `TransportErrorBehavior.Collect` to any of the four error-behavior properties. `DisposeAsync()` logs and discards collected errors; only `StopAsync()` throws them |
| **BIDI044** | Warning | A subscription — `Session.SubscribeAsync(...)`, or `ExecuteCommandAsync(...)` given `SubscribeCommandParameters` — is written before the first `AddObserver`, `AddDataCollector` or `ToObservable().Subscribe` call the same function makes for an event it names, on the same driver. The remote end may send the event as soon as it is subscribed, and an event that arrives before the observer is added is lost. A subscription to a whole module (`"log"`) covers each of its events. An observer may be added through a local that holds the module (`LogModule log = driver.Log;`), when neither the local nor the driver variable is assigned again. Not reported when an observer for the event is already added earlier in the function, or may be because the function reads the event before subscribing in a form this rule does not follow (held in a local, read through `GetModule` or another variable for the driver, or passed to a method), when the two calls are in different arms of an `if`, a `switch` or a conditional expression, or in different `catch` clauses of one `try`, when the statement that subscribes is itself a `return` or a `throw`, or its block or `switch` section returns, throws, or breaks out of a loop or `switch` holding both before reaching the observer, when the driver variable is assigned in between, or when the subscription's events or driver cannot be read at the call (parameters built in a variable, a session module held in a local) |
| **BIDI045** | Warning | A handler registered with `ObservableEventHandlerOptions.RunHandlerAsynchronously` mutates a `System.Collections.Generic` collection (`List<T>`, `Dictionary<TKey, TValue>`, `HashSet<T>`, `Queue<T>`, `Stack<T>`, `LinkedList<T>` and the sorted collections) held in a local or parameter that the handler captures: a call such as `Add`, `Remove`, `Clear`, `Enqueue` or `Push`, or a write through the indexer, also when the collection is named in parentheses, under a cast, or with `!` or `?.`. Invocations of such a handler can overlap, and those collections do not support concurrent writers. The handler is a lambda or anonymous method, written in the call or held in a local. Not reported inside a `lock` statement, in a handler that calls a synchronization method (`Monitor.Enter`, `SemaphoreSlim.Wait`/`WaitAsync`, the `LockAsync` of an async lock type and the like, but not `Task.Wait` or `Task.WaitAsync`), for a mutation in an `async` handler that no `await` can come before on any path (one that follows an `await` in a branch, a `try` or a loop is reported, and so is one that an `await` later in the same loop comes round to), for a non-`async` `Task`-returning handler, or when the option is passed through a variable |

The numbering has three gaps, because three rules were removed: BIDI018 in 0.0.48, and BIDI011 and BIDI019 in 0.0.51. None of the three is reported by the current package. The Removed Rules section of `AnalyzerReleases.Shipped.md`, in the analyzer project in the repository, records what each of them checked.

## Code Fixes

Many analyzers provide automatic code fixes. In Visual Studio or VS Code, use the lightbulb or quick-action menu on the diagnostic to apply the suggested fix.

The following analyzers have code fix providers:

- **BIDI001** — Moves the `RegisterModule()` statement before `StartAsync()`, together with any local declarations it depends on that were declared after the start (`CustomModule module = new(driver);`). No fix is offered when the registration or such a declaration awaits or calls something asynchronous (it may need the started driver), when the start, or a statement between it and the registration, assigns or declares a variable the moved statements read (an assignment, an increment or decrement, an `out` or `ref` argument, or an `out`, pattern or deconstruction variable), since it could not move with them, or reads one they assign, when such a statement uses an object the moved statements read (`resolvers.Add(resolver);`), or a structure whose members can be written, since the registration would then read the object before that statement changes it (passing the object to an asynchronous method of the driver or its modules does not count), when such a statement may leave the code (a `return` or a `throw`, say), since the registration would then run where it did not before, when such a statement calls a method of the project, a delegate or a property accessor that may change a member the moved statements read, or the other way round, when the method has no `StartAsync()` on the driver to move before (the registration is reported because an `IsStarted` test proves the driver started), when the registration is written in the statement that starts the driver (as another argument of the same `Task.WhenAll`, say) and so has no statement of its own to move, or when the registration is not a statement of the same block as the `StartAsync()` — inside an `if`, a loop or a `try`, braced or not — since hoisting it out would change whether or how often it runs, nor when the block holds a preprocessor directive, since moving a statement across one changes which configuration compiles it. No fix is offered where the registration is not inside a method with a block body — a constructor, an expression-bodied member, or a top-level program — though the diagnostic is still reported there
- **BIDI002** — Moves the `RegisterEvent()` or `RegisterEventPrefix()` statement before `StartAsync()`, with the same dependency handling as BIDI001 and the same conditions for offering no fix
- **BIDI003** — Moves the `RegisterTypeInfoResolver()` statement before `StartAsync()`, with the same dependency handling as BIDI001 and the same conditions for offering no fix
- **BIDI004** — Adds a `CancellationToken` argument: either `CancellationToken.None`, or an existing token in scope, offered by its own name (`@params` for a parameter declared so). The second action appears only when such a token exists and can be named at the call: a local declared before it, a parameter, or a field or property, an instance one only where the call is not in a static context, and not a local or parameter of the code around a `static` lambda or local function. The type name is qualified when the file has no `using System.Threading`. The argument is named after the token parameter of the overload the rule resolved, which matters on a user-written `Module` subclass, where that parameter need not be called `cancellationToken`. Where several overloads take a token, the argument is named after the parameter of the one that accepts the arguments the call already passes. Each action is offered only when the call it produces compiles: not with an instance token inside a field initializer, where it cannot be named (CS0236)
- **BIDI005** — Adds missing event name to `Session.SubscribeAsync()` call. Offered only when that subscription is sent through the same driver variable as the observed event (`driver.Session.SubscribeAsync(...)` or `driver.ExecuteCommandAsync(...)`); a subscription on another driver is left alone, and no fix is offered. Nor is one offered when the event or the subscription is reached through a conditional access (`driver?.Log.OnEntryAdded.AddObserver(...)`, `driver?.Session.SubscribeAsync(...)`), since the event name could not be written from it as it stands. When the events are passed as an array or a collection expression, the new event is added to it, and a size written on the array (`new string[1] { "a" }`) is dropped; when they are passed as separate event names, it is added as another argument. No fix is offered when a single additional event is passed by name (`additionalEventNames: "b"`), since no argument can follow it. With more than one driver in the method, the subscription amended is one sent through the observed driver; when only another driver subscribes, no fix is offered
- **BIDI006** — Adds a `using` declaration for the handle. Offered only on C# 8 and later, since that is when using declarations arrived; below it the diagnostic still reports and the handle is left to be disposed in whichever way suits the code. Not offered where the keyword alone would not compile: a declaration directly in a switch section (CS8647), a variable the code assigns to later (CS1656), a variable whose declared type is not `IDisposable`, such as `object` (CS1674) or `IAsyncDisposable` alone (CS8418), or a declaration that a `goto` jumps across, forwards or backwards (CS8648, CS8649); nor where the declaration also declares a variable that is not reported, such as a handle the code returns, which the keyword would dispose too; nor where something that outlives the scope may still use the handle, which would then be disposed: a lambda or a local function that uses it, or a task or an object obtained from it that is returned, stored or handed on without being awaited (`return observer.WaitForCapturedTasksCompleteAsync(timeout);`)
- **BIDI007** — For an `Action<T>` handler or an `async` lambda, adds the `ObservableEventHandlerOptions.RunHandlerAsynchronously` option to the `AddObserver` call. For a non-`async` `Task`-returning lambda, converts it to an `async` lambda whose first statement is `await Task.Yield();` (rewriting `return Task.CompletedTask;` / `return <task>;` accordingly) and adds the option if it is missing. For an `async` lambda whose blocking work can run before the handler has awaited anything, inserts `await Task.Yield();` as its first statement, and adds the option if it is missing. No fix is offered when the handler is a method group, because the method declaration itself would have to change, nor when the handler argument is anything other than a lambda or an anonymous method written in the call — a handler held in a local, which the analyzer still walks, is one such shape — nor when making the handler `async` would not compile: it would put an `await` inside a `lock` (CS1996), or await a returned `null` (CS4001) or `default` (CS8716), nor when awaiting a returned task would do something else than returning it: inside a `try` with a `catch`, which would begin to handle the task's failure, or where the task has a result that may be read from a captured task, because the handle `AddObserver` returns is used to capture tasks or leaves the member (an `async` handler's task has no result), nor when a handler to be made `async` holds a conditional directive (`#if`, `#elif`, `#else`, `#endif`), nor when rewriting the handler would delete a comment or a directive. An options argument already present is kept, including one passed through a variable
- **BIDI008** — Replaces unsafe cast with pattern matching. A declaration initialized by the cast becomes the pattern variable, and every later statement through the last one that uses it (or a local declared by a moved statement) moves into the `if` block; a cast nested inside a declaration's initializer moves the declaration into the block the same way, so the declared variable stays in scope for its uses. Such a declaration must stand in a block: no fix is offered for one written as a top-level statement or directly in a `switch` section. Nor is a fix offered where the wrap would change the code: when the statements that would move always leave the member, so that wrapping them costs the method its return on every path (CS0161); when the code after an `as` conversion has code of its own for a null result — a null test in any spelling (`== null`, `is not { }`, `is not EvaluateResultSuccess`) with a branch the null case takes, a null test used as a value, a `switch` on the variable, a conditional access or a `??` on the variable, or a call that checks it (`ArgumentNullException.ThrowIfNull(success)`, `Assert.NotNull(success)`, `ReferenceEquals(success, null)`) — which the pattern variable would turn into dead code; when an expression statement wrapped on its own assigns a local declared outside it, which would no longer be definitely assigned after it (CS0165); or when the cast operand names something declared inside the statement being wrapped, such as the parameter of an expression-bodied lambda (`results.Select(r => ((EvaluateResultSuccess)r).Result)`), which would not be in scope where the pattern is placed. Nor is it offered when the statement evaluates the cast only on some paths or only later — in an arm of a conditional or `switch` expression, to the right of `&&`, `||`, `??` or `??=`, after a `?.`, in a query, or in an expression-bodied lambda — since guarding the whole statement would skip it where it used to run; when a part of the statement evaluated before the cast may change what the cast operand reads, or the operand what that part reads (`Use(Next(), (EvaluateResultSuccess)Get())`), since the pattern reads the operand first; when a statement that would move, the one with the cast included, is a `using` declaration, which would dispose its resource earlier; or when the moved statements would leave behind code that no longer compiles, such as a call to a local function or a `goto` to a label that moved, a read of a variable only they assign (CS0165, CS0177), or an assignment the narrower pattern variable cannot take (CS0266). Nor is it offered when a comment or a directive would be lost. A cast inside a statement lambda is converted within the lambda's own block. The pattern variable a fix introduces (`success`, `exception`) is numbered (`success1`, ...) when that name is already in use in the member, and Fix All applies the fixes one after another so that each sees the names the others introduced. Comments around the moved statements are kept, each once, and a cast in the unbraced body of an `if` that has an `else`, or in a loop or another `if` that is that body, is wrapped in braces so the `else` stays with that `if`
- **BIDI009** — Moves the command execution after a later `StartAsync` call on the same driver. No fix is offered for a command that follows a `StopAsync()`, where the only `StartAsync` comes before it, nor for a command written in the statement that starts the driver (as an earlier argument of the same `Task.WhenAll`, say). Later commands in the same block that BIDI009 also reports, and that would move after the same `StartAsync`, move with it, so every command keeps the order it was written in, whether the fixes are applied one at a time or all at once; any other statement between them stays ahead of `StartAsync`. The command may move into a block nested around the start that is entered unconditionally and exactly once, such as a `try` or a `using` body, but not into an `if`, a loop or a `switch` section, and not into an unbraced embedded statement, which is no statement list at all. A command that declares a local, as a declaration or inside an expression, is moved only when every use of that local still follows the declaration and stays inside the block it lands in. No fix is offered where either block holds a preprocessor directive, or where the command and a statement left ahead of `StartAsync` share a variable that either of them assigns or declares, as an increment, an `out` variable or a deconstruction does (CS0165, CS0841), or where such a statement uses an object the command reads (`parameters.Url = url;`), which it may change, or may leave the code or call project code that changes a member the command reads, as for BIDI001. As for BIDI001, no fix is offered where the command is not inside a method with a block body — a constructor, an expression-bodied member, or a top-level program — though the diagnostic is still reported there — nor where the result would not compile
- **BIDI010** — Adds `await` to the fire-and-forget command, offered only where `await` is legal: the nearest enclosing function must be `async`, or the call must be a top-level statement, and no `lock` or `unsafe` statement may stand in between. A call made through a null-conditional receiver is awaited as a whole rather than at the inner invocation, and is coalesced to an already-completed awaitable — `await (driver?.Session.StatusAsync() ?? Task.CompletedTask);`, or `?? default` where the operation returns a `ValueTask` — so that a null receiver still does nothing, as `?.` asked, instead of throwing on an awaited null. A call that a longer chain continues from, in parentheses or not, is awaited through the end of the chain: `await (driver.StopAsync()).ConfigureAwait(false);`. A call in the initializer of a `for` statement is awaited in parentheses, `for (await (driver.StopAsync()); ...)`, since `await driver` there would declare a variable. No fix is offered for a call further inside the conditional access, as in `driver?.StopAsync().ConfigureAwait(false)`, nor where the result would not compile, which includes an `await` that a `Span<T>` or a `ref` local would have to be kept across (CS4007, CS9217)
- **BIDI012** — Adds `await driver.StopAsync()` before `DisposeAsync()` (using the receiver as written, so `this.driver` stays `this.driver`, and inside `if (driver != null)` when the disposal is `driver?.DisposeAsync()`); for `await using` forms, at the end of the scope that disposes the driver, including a top-level program. Offered only where `await` is legal, so not for a blocking `DisposeAsync().AsTask().GetAwaiter().GetResult()` in a synchronous `Dispose()`, nor in a member that takes no `async` modifier such as a constructor or a property accessor, nor inside a `lock` or `unsafe` statement, nor where a conditional directive (`#if`, `#elif`, `#else`, `#endif`) stands directly before the place the stop would go, nor where the statement that disposes the driver also declares what the driver is reached through, nor where the `DisposeAsync()` is the expression body of a member, a local function or a lambda, which has no statement to insert before. When the disposal is the unbraced embedded statement of an `if` or a loop, braces are added around both statements so the stop stays inside the branch. Where a scope ends in a `return` or a `throw`, the stop goes in front of it so that it runs; it is not offered at all when that statement's expression reads the driver, calls or awaits anything, or runs a property, an indexer or a constructor of your own code (any of which may reach the driver through a module or a wrapper held in another variable), because there is then no position that both runs and leaves the result alone; nor where the added `await` would not compile, such as one a `Span<T>` or a `ref` local would have to be kept across (CS4007, CS9217)
- **BIDI013** — Same fix as BIDI004; the two rules report the same shape and share a provider
- **BIDI014** — Replaces parameterless constructor with `.Reset*` property (qualified by the type that declares it). The property returns the constructed type, so the declaration that receives it is left as written. No fix is offered where a comment is written inside the constructor call, which the fix would delete
- **BIDI015** — Replaces string literal with `ObservableEvent.EventName` property, using the receiver as written, so `this.driver` stays `this.driver`. No fix is offered where the result would not compile, as where the driver is declared but not assigned yet (CS0165)
- **BIDI017** — Adds null-coalescing assignment before adding to nullable list; the element type is qualified when the file does not import its namespace. The receiver may begin with a call (`GetParameters().Headers`); a comment or a preprocessor directive above it stays ahead of the inserted parenthesis. A null-forgiving operator on it (`parameters.Headers!`) is dropped, since it cannot be assigned through. No fix is offered for a receiver reached through a conditional access (`parameters?.Headers`, `holder?.Parameters.Headers`), which cannot be assigned
- **BIDI020** — Inserts `observer.StartCapturingTasks()` before the offending `WaitForCapturedTasksAsync` or `WaitForCapturedTasksCompleteAsync` call, naming the observer as that call does (`observer!`, or `observer?.StartCapturingTasks()` for `observer?.WaitForCapturedTasksAsync(...)`), adding braces around both statements when the call is the unbraced embedded statement of an `if` or a loop, and as a top-level statement of its own in a top-level program. No fix is offered when a conditional directive (`#if`, `#elif`, `#else`, `#endif`) stands directly before the statement that waits, or when that statement itself declares the observer, which cannot be named before it. Fix All applies the fixes one after another, so a start that makes a later one unnecessary is not followed by it
- **BIDI023** — Same fix as BIDI007: adds `ObservableEventHandlerOptions.RunHandlerAsynchronously` to the `AddObserver` call, converting a non-`async` `Task`-returning lambda to an `async` one first; no fix for method-group handlers, nor for a handler held in a local rather than written in the call, nor for a command in the filter of an `AddDataCollector` call, which takes no options
- **BIDI026** — Two fixes: changes the `ExecuteCommandAsync<T>` type argument to the command's result type, or removes the explicit type argument so it is inferred. Neither is offered when the code uses the result as the type it asked for, because it would no longer compile with the command's result type
- **BIDI037** — Adds `[JsonInclude]` to the property, so deserialization can assign it through its non-public setter. The attribute is written as a simple name where the file imports `System.Text.Json.Serialization`, and fully qualified otherwise. On a partial property it is added to the part that carries `[JsonPropertyName]`. No fix is offered when a conditional directive (`#if`, `#elif`, `#else`, `#endif`) separates the last attribute from the declaration
- **BIDI043** — Same fix as BIDI012

## Configuration and Suppression

The analyzers ship with the severities listed above. Several rules are **Error** severity and will fail the build, so you may need to downgrade or suppress a rule in code you cannot change or that the analyzer flags as a false positive (see [Known Limitations](#known-limitations)).

**Change a rule's severity project-wide** in an `.editorconfig` file:

```ini
# Downgrade BIDI009 from error to warning for the whole project
[*.cs]
dotnet_diagnostic.BIDI009.severity = warning

# Turn a rule off entirely
dotnet_diagnostic.BIDI004.severity = none
```

**Suppress a single occurrence** with a pragma:

<!-- inline-csharp: a suppression example whose point is the diagnostic it suppresses -->
```csharp
#pragma warning disable BIDI009 // command executed before StartAsync (set up in a helper)
await driver.BrowsingContext.NavigateAsync(navParams);
#pragma warning restore BIDI009
```

**Suppress on a member** with an attribute:

<!-- inline-csharp: a suppression example whose point is the diagnostic it suppresses -->
```csharp
[System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "BIDI006:Event subscription handle should be disposed", Justification = "Observer lifetime is managed by the test fixture.")]
public void RegisterObserver() { /* ... */ }
```

**Disable one or more rules for a whole project** with `NoWarn` in the `.csproj`:

```xml
<PropertyGroup>
  <NoWarn>$(NoWarn);BIDI004;BIDI013</NoWarn>
</PropertyGroup>
```

## Rule Reference

Each rule below is addressable by anchor (for example `#bidi004`) so its diagnostic can link here. See the [Available Analyzers](#available-analyzers) table for the full firing conditions and the [Code Fixes](#code-fixes) list for which rules offer an automatic fix.

### BIDI001

**Error.** `RegisterModule()` called after `StartAsync()`. See [Common Pitfalls — Module Registration Timing](../common-pitfalls.md#module-registration-timing) and [Core Concepts — Timing Restrictions](../core-concepts.md#timing-restrictions).

### BIDI002

**Error.** A custom event registered via `RegisterEvent()`, or a family of them via `RegisterEventPrefix()`, after `StartAsync()`. See [Common Pitfalls — Module Registration Timing](../common-pitfalls.md#module-registration-timing).

### BIDI003

**Error.** `RegisterTypeInfoResolver()` called after `StartAsync()`. See [Common Pitfalls — Module Registration Timing](../common-pitfalls.md#module-registration-timing).

### BIDI004

**Info.** A command that accepts a `CancellationToken` is called without one. See [API Design Guide](api-design.md).

Every method of a module whose name ends in `Async` is judged, not a fixed list of names: if the command you are calling declares a token parameter, or has an overload that takes the same arguments and a token, and you pass none, the rule suggests one. That covers the commands of your own `Module` subclasses as well, whatever their token parameter is named — the code fix names the argument after the parameter it found. Three kinds of call are left alone: the long-running operations BIDI013 already reports at `Warning`, so that one omission is never reported twice; the driver's own lifecycle members, which are not commands; and the invocation of a delegate, which resolves to `Invoke` rather than to a command.

### BIDI005

**Warning.** An event is subscribed to locally but its name is not included in `Session.SubscribeAsync()`, so the remote end never sends it and nothing arrives. All three subscription shapes count — `AddObserver`, `AddDataCollector` and `Subscribe` on a `ToObservable()` sequence — and the code fix adds the event to an existing subscription in the same method. A subscription sent through one driver does not count for an observer on another driver the method creates. An event that carries a whole module, as the event of `goog:cdp` does, is covered by a subscription to any event of that module. See [Common Pitfalls — Event Subscription](../common-pitfalls.md#event-subscription).

### BIDI006

**Warning.** An event subscription handle is neither disposed nor unobserved. The handle is whatever `AddObserver`, `AddDataCollector`, or `Subscribe` on a `ToObservable()` sequence returns; each of the three keeps its subscription alive until it is disposed, and a collector or a subscription goes on queueing events in the meantime. See [Common Pitfalls — Resource Cleanup](../common-pitfalls.md#resource-cleanup).

### BIDI007

**Warning.** A blocking operation appears in an event handler where it runs on the transport thread. See [Common Pitfalls — Blocking the Transport Thread](../common-pitfalls.md#pitfall-blocking-the-transport-thread-with-synchronous-handlers).

Without `RunHandlerAsynchronously`, every blocking operation in the handler is reported. With the option, a handler bound to the `Action<T>` overload is not reported, because the whole action is queued to the thread pool. A non-`async` `Task`-returning handler is still reported in full, because it never yields. An `async` handler is reported only for blocking work that can run before the handler has awaited anything, including work in the operand of its first `await`, which still runs before the handler yields.

An `await` counts for an operation only when it is finished before the operation begins and runs on every path to it. One in a part of a statement or expression that may be skipped — a branch of an `if` or of a conditional expression, a `switch` section or arm, the right operand of `&&`, `||`, `??` or `??=`, what follows a `?.`, the body of a `while`, `for` or `foreach` loop, a `catch` clause, or a `try` block that has a `catch` clause — counts only for operations in that same part. So in `if (slow) { await Task.Delay(100); } Thread.Sleep(50);` the `Thread.Sleep` is reported: when `slow` is false it runs on the dispatching thread. An `await` in a nested function, and an `await using`, do not count, and a `break`, `continue` or `goto` that jumps past an `await` is not followed. BIDI016 and BIDI023 decide what runs before the handler yields in the same way.

`.Result` is not reported where the task it reads is already complete, since reading it then cannot block. That is so when the read is guarded by a test of the task's `IsCompleted` or `IsCompletedSuccessfully` — in the branch of an `if`, the arm of a conditional expression, or the right operand of `&&` or `||` that is reached only when the task is complete, or after an `if` that otherwise leaves the block (`if (!task.IsCompleted) return;`) — and when an earlier statement of an enclosing block or `switch` section awaits the task, by itself (`await task;`) or as one of the tasks given to `Task.WhenAll(...)`. The task `Task.WhenAny(...)` gives is complete (`Task<int> done = await Task.WhenAny(first, second);`), and so is one compared with it (`if (done == first)`, or `if (await Task.WhenAny(task, Task.Delay(timeout)) == task)`); the others it was given may not be. Apart from `(await Task.WhenAny(...)).Result`, the task must be named by a plain identifier (`task.Result`) for this to be recognized.

The handler is read through a cast or parentheses (`AddObserver((Func<EntryAddedEventArgs, Task>)(e => ...))`), and the call through a conditional access (`observable?.AddObserver(...)`); the code fix applies to both, adding the option to the call and rewriting the lambda inside its cast or parentheses.

The code fix adds the option. For a non-`async` lambda that returns a `Task` it also makes the handler `async`, with `await Task.Yield();` as its first statement. For an `async` lambda whose blocking work comes before the first `await`, it inserts `await Task.Yield();` at the top instead.

The filter passed to `AddDataCollector` is judged as well. The collector registers it through an observer of its own with `RunHandlerSynchronously`, so it runs on the dispatching thread for every event, and it takes no handler options — there is nothing for the code fix to add, so none is offered and the message says to keep the filter to a test of the event data:

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
// Flagged: every event the collector sees waits on this.
var collector = driver.Log.OnEntryAdded.AddDataCollector(entry =>
{
    Thread.Sleep(100);
    return entry.Level == LogLevel.Error;
});

// Not flagged: the filter only tests the event data.
var errors = driver.Log.OnEntryAdded.AddDataCollector(entry => entry.Level == LogLevel.Error);
```

### BIDI008

**Warning.** An `EvaluateResult` is cast unsafely; pattern matching (`result is EvaluateResultSuccess success`) or `TryAs<T>()` (`result.TryAs(out EvaluateResultSuccess? success)`) is suggested. When the result type is known, `As<T>()` casts without a check and throws a `WebDriverBiDiException` if it is wrong.

### BIDI009

**Error.** A module command or `ExecuteCommandAsync()` is called before `StartAsync()` (or after `StopAsync()` without a new `StartAsync()`).

### BIDI010

**Error.** An async module command is not awaited (fire-and-forget). The driver's own lifecycle
operations — `StartAsync`, `StopAsync` and `DisposeAsync` — are
reported on the same footing: an un-awaited `StartAsync` leaves the connect racing the next command,
and an un-awaited `StopAsync` discards the `AggregateException` carrying everything collected under
[`TransportErrorBehavior.Collect`](error-handling.md#collect-mode). A call whose task is consumed —
awaited, assigned, passed on, or wrapped by `AsTask`, `Preserve` or `ConfigureAwait` and then
awaited — is not reported.

The rest of the library's asynchronous surface is reported on the same footing: a `Transport`'s
or `Connection`'s `ConnectAsync`, `DisconnectAsync`, `StartAsync`, `StopAsync`,
`SendCommandAsync`, `SendDataAsync` and `DisposeAsync`, an `EventObserver<T>`'s `WaitForCapturedTasksAsync`,
`WaitForCapturedTasksCompleteAsync` and `DisposeAsync`, and an `EventDataCollector<T>`'s
`DisposeAsync`. Discarding a transport's or a connection's `DisposeAsync` leaves the connection and
its receive loop running while the caller moves on; an observer's or a collector's `DisposeAsync`
completes synchronously today, so discarding it loses nothing yet, but it is reported because its
contract allows it to become asynchronous. A wait whose task is discarded returns nothing the caller can act on. What decides is the type that *declares* the operation: an override of one of them
on your own `Connection` subclass is judged, while an asynchronous method that subclass adds of its
own is not.

### BIDI012

**Info.** `DisposeAsync()` is called without a prior `StopAsync()`. See [Error Handling — Collect Mode](error-handling.md#collect-mode).

### BIDI013

**Warning.** A long-running operation (`NavigateAsync`, `PrintAsync`, `ReloadAsync`, `StartAsync`, `WaitForCapturedTasksAsync`, `WaitForCapturedTasksCompleteAsync`) is called without a `CancellationToken`, where the method or an overload that takes the call's arguments accepts one.

### BIDI014

**Warning.** A parameterless constructor is used for a command that exposes a `.Reset*` property. See [API Design Guide — Required vs Optional Parameters](api-design.md#required-vs-optional-parameters).

### BIDI015

**Warning.** A string literal is used for an event name instead of `ObservableEvent.EventName`. The driver is
resolved from the `Session.SubscribeAsync` receiver, so it may be a local, a parameter, a field or a property,
written plainly or through `this.`, and a type deriving from `BiDiDriver` resolves its inherited module
properties. The suggested replacement is built from the receiver as written, so `this.driver.Session` yields
`this.driver.Log.OnEntryAdded.EventName`. The rule stays silent when the receiver does not root in a name at
all (`GetDriver().Session.SubscribeAsync(...)`), when the session module is held on its own with no driver to
name, and when the driver is a generic type parameter.

### BIDI016

**Warning.** Deadlock-prone synchronization appears in an `async` event handler. See [Common Pitfalls — Blocking the Transport Thread](../common-pitfalls.md#pitfall-blocking-the-transport-thread-with-synchronous-handlers).

### BIDI017

**Warning.** A value is added to a nullable list property without a `??=` initializer. See [Common Pitfalls — Null vs Empty Collections](../common-pitfalls.md#null-vs-empty-collections).

### BIDI020

**Error.** `WaitForCapturedTasksAsync()` / `WaitForCapturedTasksCompleteAsync()` is called without a prior `StartCapturingTasks()`. See [Events and Observables — Event Synchronization](../events-observables.md#event-synchronization).

### BIDI021

**Warning.** `StartCapturingTasks()` is called but no read method follows. See [Events and Observables — Event Synchronization](../events-observables.md#event-synchronization).

### BIDI022

**Warning.** In a project published with native AOT or trimming, a value is written into one of the library's `[JsonExtensionData]` dictionaries — `AdditionalData`, `CapabilityRequest.AdditionalCapabilities` or `Command.AdditionalCommandProperties` — with a type that neither the library's own context nor a context declared in the project covers. Name the type in a `[JsonSerializable]` attribute on a context of yours, which clears the warning, and register that context with the driver. The rule first filters writes by the names of the library's extension-data properties, then requires the `[JsonExtensionData]` attribute, so a dictionary added to the library under a new name needs that name added to the rule. See [API Design Guide — Protocol Extensions via AdditionalData](api-design.md#protocol-extensions-via-additionaldata) and [AOT Compatibility](aot-compatibility.md).

### BIDI023

**Warning.** A module command is called inside an `AddObserver` handler where it is issued on the transport thread. See [Common Pitfalls — Blocking the Transport Thread](../common-pitfalls.md#pitfall-blocking-the-transport-thread-with-synchronous-handlers).

Which commands are reported depends on the option and the handler, as for BIDI007:
- **Without `RunHandlerAsynchronously`:** every command in the handler.
- **With the option, `Action<T>` overload:** nothing, because the whole action is queued to the thread pool.
- **With the option, non-`async` `Task`-returning handler:** every command.
- **With the option, `async` handler:** only a command that can be issued before the handler has awaited anything, including one that is itself the first thing awaited. An earlier `await` counts only when it runs on every path to the command, as described under [BIDI007](#bidi007): a command after `if (slow) { await Task.Delay(100); }` is reported.

The code fix works the same way as BIDI007's.

Handlers of `OnLogMessage` and `OnEventHandlerErrorOccurred` are not reported, because these events are delivered in the background and their handlers can wait for commands (see [Delivery of Diagnostic Events](../events-observables.md#delivery-of-diagnostic-events)).

The filter passed to `AddDataCollector` is judged as well: it runs on the dispatching thread for every event and takes no handler options, so a module command issued from it can neither be offloaded nor made safe by an option, and no code fix is offered. Collect the event and issue the command where the collected data is read.

### BIDI024

**Error.** `StartAsync()` is called a second time on the same driver, even after `StopAsync()`. A driver serves one session, so the call throws `WebDriverBiDiConnectionException`. Create a new driver to connect again (see [One Session for Each Driver](connection-management.md#one-session-for-each-driver)). A second call after a start that may have failed, such as one in a `catch` clause, is not reported.

### BIDI025

**Warning.** An `async void` method is passed as an `AddObserver` handler, binding it to the `Action<T>` overload. Its exceptions become unobserved async-void faults and its asynchronous work is not tracked. Declare the handler as `async Task` so it binds to the `Func<T, Task>` overload.

### BIDI026

**Error.** An explicit `ExecuteCommandAsync<T>` type argument does not match the result type of the supplied parameters object. The call binds to the non-generic `ExecuteCommandAsync(CommandParameters)` overload and throws `WebDriverBiDiException` at runtime because the response cannot be converted to `T`. Match the type argument to the command's result type, or let it be inferred.

Only a type argument unrelated to the command's result type is reported. A base type of the result type always converts. A type derived from it, such as `EvaluateResultSuccess` for `script.evaluate`, whose result type is `EvaluateResult`, converts whenever the response is of that type, so the call throws only for a response of another type (an `EvaluateResultException`, in that example); the rule cannot know which the remote end will send and stays silent.

### BIDI027

**Error.** `RegisterEvent()` is called with a built-in protocol event name (such as `"log.entryAdded"`). Modules register those names in their constructors, so `RegisterEvent` throws `ArgumentException` at runtime. Use `RegisterEvent` only for custom events; observe a built-in event through its `ObservableEvent` property and `Session.SubscribeAsync`.

### BIDI028

**Warning.** A compile-time-constant value assigned to a command-parameter property falls outside the WebDriver BiDi specification range that the property's `[SpecRange]` attribute declares. Either bound of a range may be exclusive: an upper bound through the specification's CDDL `...` operator, and a lower bound through its `.gt` control (`SetViewportCommandParameters.DevicePixelRatio` must be greater than `0.0`). A constant equal to an exclusive bound is also flagged. The library deliberately does not validate these ranges at run time—the value is representable on the wire—but a conforming remote end rejects it when the command executes. Only compile-time constants are checked; runtime or dynamic values, `null`, and a property's declared reset sentinel value are never flagged.

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
// Flagged: Quality's specification range is [0.0, 1.0].
ImageFormat format = new ImageFormat("image/png") { Quality = 1.5 };

// Not flagged: within range.
ImageFormat format = new ImageFormat("image/png") { Quality = 0.9 };

// Not flagged: MaxDomDepth's range is [0, ∞), and SerializationOptions.InfiniteMaxDomDepth (-1) is its sentinel for no depth limit.
SerializationOptions options = new SerializationOptions { MaxDomDepth = SerializationOptions.InfiniteMaxDomDepth };
```

This is a `Warning` by design so it never blocks a build; downgrade or suppress it (see [Configuration and Suppression](#configuration-and-suppression)) if you intend to send an out-of-range constant.

### BIDI029

**Error.** A driver is used after it has been disposed. `BiDiDriver.DisposeAsync` marks the driver disposed before it releases anything, and `StartAsync`, `ExecuteCommandAsync`, `RegisterEvent`, `RegisterEventPrefix`, `RegisterModule`, `GetModule` and `RegisterTypeInfoResolver` all throw `ObjectDisposedException` from that point on — as does every module command, which reaches the same guard through `ExecuteCommandAsync`. The rule recognizes a command of a module by a name ending in `Async`. Disposal is terminal, so the only remedy is a new driver.

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
BiDiDriver driver = new BiDiDriver();
await driver.StartAsync(url);
await driver.DisposeAsync();

// Flagged: the driver is disposed.
await driver.Session.StatusAsync();

// Also flagged: a disposed driver cannot be started.
await driver.StartAsync(url);
```

`StopAsync()` and a second `DisposeAsync()` are not flagged, because neither throws on a disposed driver, and neither is reaching an observable event through a module property (`driver.Log.OnEntryAdded.AddObserver(...)` touches no disposal guard). The implicit disposal of `await using (driver) { ... }` counts as a disposal for the statements that follow it, and so does a `DisposeAsync()` made through a cast to `IAsyncDisposable`. Rebinding the variable clears the state:

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
await driver.DisposeAsync();
driver = new BiDiDriver();

// Not flagged: the name refers to a different driver now.
await driver.StartAsync(url);
```

The disposal state is tracked per local variable through `if`/`else`, `switch`, `try`/`catch`/`finally`, the conditional (`?:`) and `switch` expressions, the `&&`, `||`, `??` and `??=` operators (whose right operand may not be evaluated), and `for`/`foreach`/`while` loops (whose body may run zero times), and a use is reported only when the driver is disposed on every path that reaches it — so a dispose in one branch, or one in a `try` whose `catch` uses the driver, is not reported. A dispose in a `finally` block counts for the code after the `try`, because the block runs however the `try` ends. A driver disposed or reassigned inside a lambda or local function is not tracked at all, since a nested function runs when its delegate is invoked rather than where it is written.

### BIDI030

**Warning.** `StartCapturingTasks()` is called on an `EventObserver` that already has an active capture session. An observer permits one session at a time; the second call throws `WebDriverBiDiException`. This is the companion of [BIDI020](#bidi020), which reports the opposite mistake.

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
observer.StartCapturingTasks();

// Flagged: a session is already active.
observer.StartCapturingTasks();
```

`StopCapturingTasks()` ends the session, and so may a wait: `WaitForCapturedTasksAsync` and `WaitForCapturedTasksCompleteAsync` end it themselves when they collect the full batch they were asked for. Because whether that happened is a runtime outcome, a start after either is never reported:

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
observer.StartCapturingTasks();
Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(10));

// Not flagged: the wait may have ended the session.
observer.StartCapturingTasks();
```

As with BIDI020, the state is tracked per local variable and merged across branches and `for`/`foreach`/`while` loops; a start is reported only when a session is certainly active on every path that reaches it. Assigning to the variable replaces the observer it names, and the replacement's session is unknown, so a start after the assignment is not reported either.

### BIDI031

**Info.** The handle that `AddObserver`, `AddDataCollector`, or `Subscribe` on a `ToObservable()` sequence returns is discarded, so nothing can remove the subscription later: `Dispose()` is a member of that handle, an observer also accepts `Unobserve()`, and `RemoveObserver` needs an observer's `Id`.

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
// Flagged: nothing can remove this observer.
driver.Log.OnEntryAdded.AddObserver(entry => Console.WriteLine(entry.Text));

// Not flagged: the handle is kept, and disposal removes the observer.
using EventObserver<EntryAddedEventArgs> observer =
    driver.Log.OnEntryAdded.AddObserver(entry => Console.WriteLine(entry.Text));
```

This is reported at `Info` rather than as a warning because a subscription meant to last as long as the driver is a legitimate design, and one added that way never needs removing. An explicit discard (`_ = driver.Log.OnEntryAdded.AddObserver(...)`) records that intent and is never reported. A `Subscribe` call is recognised by its receiver rather than its return type, because `IObservable<T>` declares the method as returning `IDisposable`; only an observable over this library's event arguments is matched.

### BIDI032

**Warning.** An observer is added to `Connection.OnDataReceived` on a connection that the same method wraps in a `Transport`. That event hands its observer ownership of a pooled buffer instead of broadcasting a copy, so it admits one observer, and the transport claims it when it is constructed. See [Connection Management — Inspecting Protocol Traffic](connection-management.md#inspecting-protocol-traffic).

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
WebSocketConnection connection = new();
Transport transport = new(connection);

// Flagged: the transport already observes OnDataReceived, so this throws.
connection.OnDataReceived.AddObserver(e => Console.WriteLine(e.Data.Length));

// Not flagged: to see traffic, observe the connection's log at Trace level.
connection.LogLevel = WebDriverBiDiLogLevel.Trace;
connection.OnLogMessage.AddObserver(e => Console.WriteLine(e.Message));
```

The rule is reported only when the connection is a local or a parameter that the method also passes to a `Transport` constructor, in either order: adding the observer after the transport throws when it is added, and adding it before makes the transport's constructor throw. Observing the event on a connection that no transport wraps is valid, so a connection handed in from elsewhere is not judged.

### BIDI033

**Error.** An entry written to an extension-data dictionary reuses the name of a property the owning object already serializes. The object would carry the name twice, so sending it throws `WebDriverBiDiSerializationException`. See [API Design Guide — Protocol Extensions via AdditionalData](api-design.md#protocol-extensions-via-additionaldata).

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
SetTimeZoneOverrideCommandParameters parameters = new();

// Flagged: "timezone" is the name the TimeZone property is sent under.
parameters.AdditionalData["timezone"] = "UTC";

// Not flagged: set the typed property, and keep the dictionary for names the type does not write.
parameters.TimeZone = "UTC";
parameters.AdditionalData["goog:extension"] = true;
```

Only an entry whose name is a constant is judged. The serialized names are read from the owner's static type, so a collision with a name that only a derived type writes is not reported, and neither is one with a name the library writes through a member internal to it, which a referenced assembly does not expose.

### BIDI034

**Warning.** A `[JsonSerializable]` attribute on a serializer context names one of the library's protocol envelope types. See [AOT Compatibility — Create a Source-Generated Serializer Context](aot-compatibility.md#step-2-create-a-source-generated-serializer-context).

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
[JsonSerializable(typeof(CustomCommandResult))]           // Not flagged: your own result type.
[JsonSerializable(typeof(CommandResponseMessage<CustomCommandResult>))] // Flagged: a library envelope.
internal partial class CustomModuleJsonContext : JsonSerializerContext
{
}
```

The envelopes' members are internal to the library, so a context in another assembly cannot generate working metadata for them. The transport reads the envelopes itself and asks a registered resolver only for your result and event args types, so removing the attribute loses nothing.

### BIDI035

**Error.** The parameterless `EventInfo<T>.ToEventArgs<TEventArgs>()` is asked for a type other than `T`. That overload returns the event data itself as the event args, so it throws `WebDriverBiDiException` for any other type, a base or derived type included. See [Custom Modules — What the invoker receives](custom-modules.md#what-the-invoker-receives).

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
driver.RegisterEvent<ShoppingEventArgs>("shop.cartUpdated", async info =>
{
    // Flagged: the event data is a ShoppingEventArgs, not a CartEventArgs.
    CartEventArgs cart = info.ToEventArgs<CartEventArgs>();

    // Not flagged: the event's own type, or a factory that builds the other type.
    ShoppingEventArgs shopping = info.ToEventArgs<ShoppingEventArgs>();
    CartEventArgs built = info.ToEventArgs(data => new CartEventArgs(data.CartId));
});
```

### BIDI036

**Warning.** A constant connection string that is not an absolute `ws://` or `wss://` URL is passed to `StartAsync` on a driver that uses the default WebSocket transport, which rejects it with `ArgumentException`. See [Connection Management — URL Requirements](connection-management.md#url-requirements).

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
BiDiDriver driver = new();

// Flagged: an http URL is not a WebSocket URL.
await driver.StartAsync("http://localhost:9222");

// Not flagged: the WebSocket URL the browser reports.
await driver.StartAsync("ws://localhost:9222/session");
```

It is reported at `Warning` rather than as an error because a test may pass a malformed string on purpose to check the exception. Only a driver of the library's own `BiDiDriver` type, constructed in the same method without a `Transport` and never reassigned, is judged: a driver given a transport may use a connection that accepts other strings.

### BIDI037

**Warning.** A property of a command result or event args type is mapped to a JSON name with `[JsonPropertyName]`, but the deserializer cannot assign it, because the property or its setter is not public and the property is not marked `[JsonInclude]`. What the remote end sent is diverted to `AdditionalData` and the property keeps its default. A property without `[JsonPropertyName]` is not judged, since nothing says that the remote end is meant to fill it. See [Custom Modules — Command Results](custom-modules.md#command-results).

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
public record ScreenshotResult : CommandResult
{
    // Flagged: the deserializer sees no accessor it may use.
    [JsonPropertyName("data")]
    public string Data { get; internal set; } = string.Empty;

    // Not flagged: the attribute opts the internal setter in, which is the library's own pattern.
    [JsonPropertyName("format")]
    [JsonInclude]
    public string Format { get; internal set; } = string.Empty;
}
```

The rule judges a type that derives from `CommandResult` or `WebDriverBiDiEventArgs`. A type one of their properties names is deserialized just as surely but is not judged, because it is reached only through that property's type.

### BIDI038

**Error.** A capture member of an `EventObserver<T>` is called after the observer has been disposed. Disposal unsubscribes the observer and closes any capture session it holds, and `StartCapturingTasks`, `WaitForCapturedTasksAsync`, `WaitForCapturedTasksCompleteAsync` and `GetCapturedTasks` throw `ObjectDisposedException` from that point on. An observer cannot be resubscribed, so the remedy is a new observer from the event.

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(OnEntry);
Task[] captured = observer.GetCapturedTasks();
observer.Dispose();

// Flagged: the observer is disposed.
observer.StartCapturingTasks();

// Not flagged: neither throws on a disposed observer.
observer.StopCapturingTasks();
observer.Unobserve();
```

The rule shares BIDI029's walk, so it judges a local observer the same way: the disposal must be certain on every path that reaches the use, an observer disposed or rebound inside a lambda or local function is not tracked at all, and only a call on the observer variable itself is judged.

### BIDI039

**Error.** `GetCollectedEventData()` is called on an `EventDataCollector<T>` after the collector has been disposed. Disposal unsubscribes the collector's observer from the event and completes the channel it collects into, and reading the collected data throws `ObjectDisposedException` from that point on. A collector cannot be resubscribed, so the remedy is a new collector from the event. This is the companion of BIDI038 for the handle `AddDataCollector` returns.

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
EventDataCollector<EntryAddedEventArgs> collector = driver.Log.OnEntryAdded.AddDataCollector();
IReadOnlyList<EntryAddedEventArgs> entries = collector.GetCollectedEventData();
collector.Dispose();

// Flagged: the collector is disposed.
entries = collector.GetCollectedEventData();

// Not flagged: neither throws on a disposed collector.
string description = collector.ToString();
collector.Dispose();
```

`GetCollectedEventData()` is the collector's only member that throws once it is disposed, so it is the only one reported. The `Events` sequence is not: its channel is completed by the disposal, so an `await foreach` over it simply ends, which the rule cannot express as a call in any case.

The rule shares BIDI029's walk, so it judges a local collector the same way: the disposal must be certain on every path that reaches the use, a collector disposed or rebound inside a lambda or local function is not tracked at all, and only a call on the collector variable itself is judged. Written as the documentation recommends — `await using EventDataCollector<T> collector = ...` — disposal happens at the end of the scope, so nothing inside it can be reported.

### BIDI040

**Error.** A `Transport` or a `Connection` is used after it has been disposed. Each marks itself disposed before releasing anything, and from then on a transport's `ConnectAsync`, `SendCommandAsync` and `RegisterTypeInfoResolver` throw `ObjectDisposedException`, as does a connection's `StartAsync`, while its `SendDataAsync` throws `WebDriverBiDiConnectionException` because the connection is no longer active. Disposal is terminal, so the remedy is a new transport or connection. This is the companion of BIDI029 for the objects a driver is built on.

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
Transport transport = new Transport(connection);
await transport.DisposeAsync();

// Flagged: the transport is disposed.
await transport.ConnectAsync(url);

// Not flagged: neither throws on a disposed transport.
await transport.DisconnectAsync();
await transport.DisposeAsync();
```

Only the members listed above are reported, since only they throw. A call is judged only when it binds to the library's own `Transport` or `Connection` member, and the method constructs no instance of a type that overrides it: a derived type's override need not call the base member, so whether it throws is unknown, however the local is declared. The rule shares BIDI029's walk, so the disposal must be certain on every path that reaches the use, a variable disposed or rebound inside a lambda or local function is not tracked, and passing the variable to other code by value does not stop the tracking, because nothing can undo a disposal. Passing it by `ref` or `out` does, because the callee can assign another object to it.

### BIDI041

**Warning.** A `BiDiDriver`, `Transport` or `Connection` is created into a local and never disposed. Each holds a connection to the remote end and the task that reads from it, and releases them only when disposed. The usual remedy is an `await using` declaration; BIDI012 then suggests stopping a driver before its disposal.

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
// Flagged: the driver is never disposed.
BiDiDriver driver = new BiDiDriver();
await driver.StartAsync(url);

// Not flagged: disposed at the end of the scope.
await using BiDiDriver owned = new BiDiDriver();

// Not flagged: the driver owns the transport, which owns the connection.
WebSocketConnection connection = new WebSocketConnection();
Transport transport = new Transport(connection);
await using BiDiDriver custom = new BiDiDriver(TimeSpan.FromSeconds(30), transport);
```

Only an instance the method creates with `new` is judged, since one from a factory or a parameter may be owned elsewhere. Handing the instance to anything else, by returning it, storing it, placing it in a collection or an anonymous object, or passing it as an argument other than to a module's constructor, counts as passing on its disposal. The local's whole scope is searched, nested functions included (for a local declared under a label, that is the block holding the labeled statement), so a `DisposeAsync()` in a `finally` block or a lambda counts.

### BIDI042

**Warning.** A custom protocol type is missing from every serializer context in a project published with native AOT or trimming. Without reflection, the transport serializes a custom module's command parameters, and deserializes its command results and event payloads, only through metadata from a registered source-generated `JsonSerializerContext`. A type that no context names, and that no type a context names reaches through its properties, type arguments, array elements or `[JsonDerivedType]` attributes, fails at run time, on the first command or event that uses it. Add a `[JsonSerializable]` attribute for it to the project's context, and register the context with `RegisterTypeInfoResolver` (see [AOT Compatibility](aot-compatibility.md#custom-modules-in-aot)).

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
// Flagged in an AOT project: no context names the result type.
public record CustomResult : CommandResult;

public class CustomParameters : CommandParameters<CustomResult>
{
    public override string MethodName => "custom.command";
}

[JsonSerializable(typeof(CustomParameters))]
public partial class CustomContext : JsonSerializerContext;
```

The rule runs only where the .NET SDK enables its own trim or AOT analysis, since elsewhere the serializer falls back to reflection. It judges only types the project declares: an abstract or open generic parameters type is never serialized itself, and a library type such as `EmptyResult` is in the library's own context. For an event registered through a converter, the payload is the data the converter receives, and the event args it builds need no registration. A context in another project is not seen, so keep the context in the project that declares the types, as the AOT guide recommends.

### BIDI043

**Warning.** `DisposeAsync()` is called without a prior `StopAsync()` in a method that sets a `TransportErrorBehavior` to `Collect`. The collected errors are thrown only by `StopAsync()`; `DisposeAsync()` logs them and discards them. Detection and scope are those of BIDI012. See [Error Handling — Collect Mode](error-handling.md#collect-mode).

### BIDI044

**Warning.** A subscription is sent before the first observer is added for an event it names. `Session.SubscribeAsync()` tells the remote end to start sending the event, and the library delivers an event only to the observers present when it arrives, so anything sent before the observer is added is lost. As for BIDI005, an event that carries a whole module is named by a subscription to any event of that module. See [Common Pitfalls — Event Subscription](../common-pitfalls.md#event-subscription).

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
// Flagged: entries logged before the next line runs are never seen.
await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));
driver.Log.OnEntryAdded.AddObserver(e => Console.WriteLine(e.Text));

// Not flagged: the observer is in place when the first event can arrive.
driver.Network.OnBeforeRequestSent.AddObserver(e => Console.WriteLine(e.Request.Url));
await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Network.OnBeforeRequestSent.EventName));
```

The diagnostic is reported on the subscription, once for each event, and names the late call as an additional location. Both calls must be written in the same function, a lambda or local function counting as its own, and must name the driver the same way: a local, a parameter, or a field or property of the current object. Once one observer for an event precedes the subscription, later observers for that event are not reported; adding a short-lived observer to an event that is already being observed is an ordinary thing to do. The rule has no code fix, because moving either call can change what the statements between them do.

### BIDI045

**Warning.** A handler registered with `RunHandlerAsynchronously` mutates a non-thread-safe collection that it captures. With that option the handler for one event can still be running when the next event arrives, so two invocations can write to the collection at once.

<!-- inline-csharp: written to trip the analyzer under discussion, so it cannot compile in the snippets project -->
```csharp
List<string> urls = [];
ConcurrentBag<string> safeUrls = [];

// Flagged: two requests can arrive close enough together for both handlers to call Add at once.
driver.Network.OnBeforeRequestSent.AddObserver(
    e => urls.Add(e.Request.Url),
    ObservableEventHandlerOptions.RunHandlerAsynchronously);

// Not flagged: a concurrent collection, or a lock around every access.
driver.Network.OnBeforeRequestSent.AddObserver(
    e => safeUrls.Add(e.Request.Url),
    ObservableEventHandlerOptions.RunHandlerAsynchronously);
```

The rule reports only what it can see is shared and unguarded: a local or parameter of one of the `System.Collections.Generic` collection types, captured by a lambda handler. A collection held in a field, one typed as an interface, and a handler passed as a method group are not judged. An `Action<T>` handler is queued to the thread pool whole, so every mutation in it is reported; an `async` handler is reported only for what follows its first `await`, since what precedes it runs on the dispatching thread one event at a time. That earlier part can still race with code elsewhere that reads the collection, which this rule does not look for. A handler registered without the option runs one event at a time and is not reported.

## Related Documentation

| Analyzer Topic | See Also |
|----------------|----------|
| Registration timing (BIDI001, BIDI002, BIDI003) | [Common Pitfalls - Module Registration Timing](../common-pitfalls.md#module-registration-timing) |
| Event subscription (BIDI005, BIDI044) | [Common Pitfalls - Event Subscription](../common-pitfalls.md#event-subscription) |
| Blocking handlers (BIDI007, BIDI016) | [Common Pitfalls - Blocking the Transport Thread](../common-pitfalls.md#pitfall-blocking-the-transport-thread-with-synchronous-handlers) |
| Shared state in concurrent handlers (BIDI045) | [Common Pitfalls - Thread Safety](../common-pitfalls.md#thread-safety) |
| Module commands in event handlers (BIDI023) | [Common Pitfalls - Blocking the Transport Thread](../common-pitfalls.md#pitfall-blocking-the-transport-thread-with-synchronous-handlers) |
| Driver, transport and connection disposal (BIDI041) | [Core Concepts - Proper Disposal](../core-concepts.md#proper-disposal) |
| Observer disposal (BIDI006, BIDI031) | [Common Pitfalls - Resource Cleanup](../common-pitfalls.md#resource-cleanup) |
| Driver lifecycle and disposal (BIDI012, BIDI043) | [Error Handling - Collect Mode](error-handling.md#collect-mode) |
| Use after disposal (BIDI029, BIDI038, BIDI039, BIDI040) | [Core Concepts - Proper Disposal](../core-concepts.md#proper-disposal) |
| Nullable collections (BIDI017) | [Common Pitfalls - Null vs Empty Collections](../common-pitfalls.md#null-vs-empty-collections) |
| Reset parameters (BIDI014) | [API Design Guide - Required vs Optional Parameters](api-design.md#required-vs-optional-parameters) |
| Capture session ordering (BIDI020, BIDI021, BIDI030) | [Events and Observables - Event Synchronization](../events-observables.md#event-synchronization) |
| AdditionalData and AOT (BIDI022) | [API Design Guide - Protocol Extensions via AdditionalData](api-design.md#protocol-extensions-via-additionaldata), [AOT Compatibility](aot-compatibility.md) |
| Extension data names (BIDI033) | [API Design Guide - Protocol Extensions via AdditionalData](api-design.md#protocol-extensions-via-additionaldata) |
| Connection data observers and URLs (BIDI032, BIDI036) | [Connection Management - Inspecting Protocol Traffic](connection-management.md#inspecting-protocol-traffic), [Connection Management - URL Requirements](connection-management.md#url-requirements) |
| Serializer contexts (BIDI034, BIDI042) | [AOT Compatibility - Create a Source-Generated Serializer Context](aot-compatibility.md#step-2-create-a-source-generated-serializer-context) |
| Custom module events (BIDI035) | [Custom Modules - What the invoker receives](custom-modules.md#what-the-invoker-receives) |
| Custom result and event args members (BIDI037) | [Custom Modules - Command Results](custom-modules.md#command-results) |

## Known Limitations

No analyzer performs whole-program flow analysis. BIDI042 compares types across the whole project, and a few rules read something declared elsewhere: BIDI022 the project's serializer contexts, BIDI037 the types that derive from the one it judges, BIDI005 and BIDI009 the source of your own driver or module types, and BIDI007 and BIDI023 the method that a handler names. Beyond that, no rule follows data across files, classes or methods. Each rule falls into one of the scopes below. Understanding which scope a given rule uses helps explain why it may not fire in a particular situation.

### Analyzer scope by rule

| Scope | What the analyzer sees | Rules |
|-------|------------------------|-------|
| **Intra-procedural** — single method body | The analyzer walks one method at a time and correlates statements within that method (e.g., "was `StartAsync` called before this line?"). It cannot see into other methods. | BIDI001, BIDI002, BIDI003, BIDI005, BIDI006, BIDI009, BIDI012, BIDI014, BIDI015, BIDI020, BIDI021, BIDI024, BIDI029, BIDI030, BIDI032, BIDI036, BIDI038, BIDI039, BIDI040, BIDI041, BIDI043, BIDI044 |
| **Per-invocation** — single call site | The analyzer examines each matching invocation in isolation (argument list, surrounding expression). There is no correlation with other statements in the method, except that BIDI017 reads the assignments and null tests before and around the call, and BIDI025 the declaration of a local that holds the handler. BIDI022 also reads the project's serializer contexts. | BIDI004, BIDI010, BIDI013, BIDI017, BIDI022, BIDI025, BIDI026, BIDI027, BIDI031, BIDI033, BIDI035 |
| **Per-expression** — single expression | The analyzer examines each matching syntactic expression (e.g., a cast, an assignment) in isolation, except that BIDI008 reads the type tests before and around the cast, and BIDI022 the project's serializer contexts. | BIDI008, BIDI022, BIDI028, BIDI033, BIDI034 |
| **Per-declaration** — single property | The analyzer reads one property declaration together with the attributes, base types and constructors of the type that declares it. For a property of an abstract type it also reads the constructors of the types in the project that derive from it. It sees no call site and no method body, so it cannot tell whether the type is ever deserialized. | BIDI037 |
| **Compilation-wide** — the whole project | The analyzer collects the types every file of the project declares, uses, and names in `[JsonSerializable]` attributes, and compares them when the compilation ends, so its diagnostics appear in a build and in full-solution analysis rather than as a single file is edited. | BIDI042 |
| **Per-invocation with handler-body descent** — call site plus the callback it passes | The analyzer inspects each matching `AddObserver(...)` call — and, for BIDI007 and BIDI023, each `AddDataCollector(...)` call — and also walks into the callback body to look for patterns. When the handler is an inline lambda, the body is right there. When the handler is passed as a method reference (e.g., `AddObserver(this.HandleEvent)`), BIDI007 and BIDI023 resolve the reference and walk that method body too, in whichever file it is declared (for a partial method, its implementing declaration), and they walk a handler held in a local initialized with a lambda as that lambda; BIDI016 inspects only inline `async` lambda handlers and does not follow method references. BIDI045 inspects a lambda or anonymous-method handler, written in the call or held in a local, since only those capture the registering method's variables. None of them continue transitively into further methods that the handler body calls. | BIDI007, BIDI016, BIDI023, BIDI045 |

The five lifecycle rules that track a driver's started state — BIDI001, BIDI002, BIDI003, BIDI009 and BIDI024 — all read a test of `driver.IsStarted` on a tracked local as settling that state on each path the test guards: the `if` arms, the arms of a conditional expression, the right operand of `&&` or `||`, the block of a `catch` whose filter it is, a `switch` expression arm whose `when` clause it is, and the body of a `while` or `for` loop whose condition it is. A loop is left when its condition is false, so the test also settles the code after a `while`, `for` or `do`/`while` loop; a `break` of the loop's own leaves it with the state at the `break` instead. The receiver may be wrapped (`driver!.IsStarted`, `((BiDiDriver)driver).IsStarted`), and the test may be negated, compared with `true` or `false`, or matched with `is` or `is not` against one. Any other condition that reads the driver's `IsStarted` — a compound condition, a `switch` on it, a `case` label's `when` clause, or a property pattern such as `driver is { IsStarted: false }` — may establish either state, so the rules stop tracking that driver rather than guess. A value captured into another variable first (`bool started = driver.IsStarted; if (!started) { ... }`) is not seen as a test at all, and the state before it is carried into both arms, so BIDI024 can report a start that such a guard protects; test `driver.IsStarted` directly.

An event can be subscribed to in three ways — `AddObserver`, `AddDataCollector`, and `Subscribe` on a `ToObservable()` sequence — and the rules differ in how many of them they judge, because the three deliver events differently. BIDI005, BIDI006, BIDI031, BIDI032 and BIDI044 judge all three: every one of them needs the same remote subscription, made after it is added, and holds an undisposed handle. BIDI007 and BIDI023 add the filter of `AddDataCollector`, which the library runs synchronously on the dispatching thread, but not `Subscribe`, whose `IObserver<T>.OnNext` is called from a background drain loop and blocks nothing. BIDI016 and BIDI025 stay with `AddObserver` alone: both judge an `async` handler, and a filter is a `Func<T, bool>` that no `async` lambda can bind to. So does BIDI045, since `RunHandlerAsynchronously` is an option of `AddObserver` only.

BIDI022 and BIDI033 each sit in two tiers because they register two shapes: the `Add` and `TryAdd` invocations, and the indexer and object-initializer assignments. Each is judged on its own, with no correlation between them. BIDI036 examines a single `StartAsync` call, but reads the declaration of the local it is made on, and the block that local is declared in, to see how the driver was constructed.

### What this means in practice

If you split setup across helper methods (common in test frameworks or automation wrappers), analyzers in the **intra-procedural** or **per-invocation** tiers will not correlate calls in different methods:

<!-- inline-csharp: a sketch of two helper methods with elided bodies, not compilable code -->
```csharp
// SetupAsync() — `driver` is a field, so nothing here is tracked at all: BIDI001 begins
// tracking only at a local initialized with a driver, and BIDI009 at one that constructs it.
async Task SetupAsync() { driver = new BiDiDriver(); await driver.StartAsync(...); }

// TestAsync() — BIDI001 cannot detect that StartAsync was called in SetupAsync
async Task TestAsync() { driver.RegisterModule(new CustomModule(driver)); } // no diagnostic
```

BIDI005 takes the same view of a subscription made in another method. It judges only a driver the method creates
and keeps, so an observer added to a field driver in a test is not reported, whether or not a set-up method
subscribed it:

<!-- inline-csharp: a sketch of two helper methods with elided bodies, not compilable code -->
```csharp
// SetupAsync() subscribes the field driver to log.entryAdded.
async Task SetupAsync() { await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName)); }

// TestAsync() — BIDI005 cannot see SetupAsync's subscription, so it does not judge this driver
async Task TestAsync() { using EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(...); } // no diagnostic
```

BIDI007 and BIDI023 are the exceptions: they will follow a single hop from an `AddObserver(...)` call to a method reference used as the handler, but they will not walk further than that. BIDI016 analyzes only inline `async` handlers; a handler passed as a method reference is not analyzed. All three treat the three spellings of an inline handler alike — a simple lambda, a parenthesized lambda, and an anonymous method written with the `delegate` keyword.

Every intra-procedural rule except BIDI036 and BIDI041 takes its analysis roots from the statements of a method, a constructor, or a top-level program. Those two examine a `StartAsync` call or a local wherever it is written, a property accessor or a lambda in a field initializer included. The **state-tracking** rules — BIDI001, BIDI002, BIDI003, BIDI009, BIDI020, BIDI024, BIDI029, BIDI030, BIDI038, BIDI039 and BIDI040 — walk those statements in order and do not descend into a lambda, an anonymous method, or a local function, because that code runs when the delegate is invoked rather than where it is written. The clauses of a LINQ query after its first source run when the query is enumerated, so these rules, and the walks into a handler's body, do not descend into them either. A driver or an observer *declared inside* one of those is therefore never tracked by them, and they report no diagnostic for it:

<!-- inline-csharp: written to show what the analyzer does not report, so it cannot compile in the snippets project -->
```csharp
// No state-tracking rule looks here: the driver is declared inside the lambda.
// BIDI041, which tracks no state, still reports that it is never disposed.
Func<Task> run = async () =>
{
    BiDiDriver driver = new BiDiDriver();
    await driver.Session.StatusAsync();   // no BIDI009, though the driver was never started
};
```

The state-tracking rules treat the body of a `for`, `foreach` or `while` loop as a path that may not run, exactly like the branch of an `if` with no `else`: a start, a stop, a disposal or a capture session opened inside the loop is not certain for the code after it, while within one execution of the body the earlier statements of that body are certain. A `do`/`while` body runs at least once. A `break` leaves a loop or a `switch` statement with the state it is reached with, and a `continue` ends the iteration with it, so a call that follows the jump in the body is not certain for the code after it. A jump that leaves a `try` statement runs its `finally` block on the way, so what that block does counts where the jump lands. A `goto`, `goto case` and `goto default` included, runs statements in an order these rules do not follow, so they report nothing in a method that contains one, nor in a method whose statements or expressions are nested more than 100 deep, as only generated code is. The state-tracking rules also allow for a later iteration entered from the end of an earlier one, which may have started or stopped the driver, opened or closed the session, or rebound the variable: a call under a branch in the loop body, which the first iteration may skip, is judged against what an earlier iteration can leave too. The same goes for the part of a loop condition that may be skipped when it is first tested, such as the right operand of `&&`. A call that every iteration makes is judged against the first iteration alone, because if it throws there, no later iteration is reached.

The sections of a `switch` statement are paths that exclude each other, like the branches of an `if`. Without a `default` section, matching no section is one more path. Labels and arms are tried in order, and a `when` clause that is false has still run, so what it does may hold for every label and arm tried after it, for `default`, and for the code after the statement. The state-tracking rules do not set apart a path that ends in `return` or `throw`: its state is merged with the others, so a mistake after `if (flag) { await driver.StopAsync(); } else { return; }` is not reported.

The state-tracking rules track each local variable from its declaration. A later declaration of the same name in a sibling scope, whether a local, a `foreach` variable, or a pattern, `out` or deconstruction variable, is a different variable, and the state of the earlier one does not carry over to it. A variable a `case` label or a `switch` expression arm declares is a new variable too, and none of the rules judge a call through a field or a query range variable that shares the name of a local whose scope has ended.

The state-tracking rules treat a `try` statement the same way as each other:
- **`catch`:** a `catch` clause may begin after any part of the `try` block has run. It is judged against every state that partial run could leave, so a call in it is reported only when that is certain whichever part ran.
- **After the `try`:** the code that follows is reached by the `try` block or a `catch` clause completing, and the paths are merged as the branches of an `if` are.
- **`finally`:** a `finally` block runs on every way out of the `try`. The code in it is judged against every state any of those ways could leave, a `return` or an exception part of the way through a `catch` clause included. What it does then holds for the code after the statement: a `StopAsync()`, a `DisposeAsync()` or a `StopCapturingTasks()` in a `finally` counts for the calls that follow, and so does a start.

The rules that track a driver (BIDI001, BIDI002, BIDI003, BIDI009, BIDI024 and BIDI029) also fork expressions:
- **Conditional and `switch` expressions** are forked the way `if` and `switch` statements are.
- **`&&`, `||`, `??` and `??=`:** the right operand is walked as a path that may not run. A `StartAsync()`, `StopAsync()` or `DisposeAsync()` there is therefore not certain for the code after it.

BIDI020 and BIDI030 have no need to: `StartCapturingTasks()` and `StopCapturingTasks()` return nothing, so neither can be an operand of those expressions.

The remaining intra-procedural rules do not track order, so they search the whole body and do descend into nested functions. BIDI005, BIDI006, BIDI014, BIDI015, BIDI041 and the `await using` detection of BIDI012 and BIDI043 all work this way, which is why an observer declared inside a lambda and never disposed is still reported by BIDI006. BIDI006 narrows the search for a local handle's disposal to the block that declares it, nested functions written in that block included, so a same-named handle in a sibling block neither hides nor causes a report. BIDI044 does compare order, by position in the source, but only between calls written in the same function: a subscription in a method body is never compared with an observer added inside a lambda or local function, nor the reverse.

BIDI021 sits between the two groups. It tracks order like the state-tracking rules — the read has to follow the `StartCapturingTasks()` call — but it also looks inside nested functions, because handing the read to `Task.Run` is an ordinary way to write one. A read written inside a lambda, an anonymous method or a local function cannot be placed in the textual order, so it is treated as deferred and satisfies every `StartCapturingTasks()` call on that observer in the member, wherever the nested function is written. A `StartCapturingTasks()` call inside a nested function is not tracked at all, for the same reason. A read anywhere in a loop that encloses the `StartCapturingTasks()` call also counts, even one written before the call, because it reads the session on the next iteration. In a member with a `goto` to a label, a read anywhere counts, since any part of the member may run again.

BIDI001, BIDI002, BIDI003, BIDI009 and BIDI024 go further in the other direction. Because they report an **Error**, they report only when certain, so they stop tracking a driver that this method hands to something else or gives another name — passed as an argument, returned, assigned to a field or to another variable, placed in a collection, used as the receiver of an extension method or property (the members of a C# 14 `extension` block included) or of a method that a type derived from the driver declares itself, or whose `StartAsync` or `StopAsync` is taken as a method group (`await RetryAsync(driver.StartAsync, url)`) — since the code it was handed to, or code that uses the other name, may start or stop it. The test is the other way round from that list: a driver stays tracked only while every mention of it is a receiver (`driver.Session`, `driver!.StartAsync(url)`, `driver?.StopAsync()`), an assignment target, an operand of `==` or `!=`, a type test or a pattern that declares no variable (`driver is null`), or the resource of a `using` statement. Any other mention stops the tracking, so `driver as IBiDiDriverLifecycleManager`, `other ?? driver`, `driver is BiDiDriver alias`, `switch (driver)`, a lambda that returns the driver, an anonymous object that holds it and a `ref` local all do. A local that is given the driver, by its initializer or by assignment, is another name for it and is not tracked either. A method that overrides one of the library's, such as an override of `StartAsync`, is still read as the library's operation. The one argument position that does not count is a module's constructor: `driver.RegisterModule(new CustomModule(driver))` hands the driver to a module, which holds it to issue commands and cannot start it. They do not track a driver constructed with a `Transport` either, since connecting that transport directly starts the driver.

<!-- inline-csharp: calls an undefined helper to show where tracking stops -->
```csharp
BiDiDriver driver = new BiDiDriver();
await StartHelperAsync(driver);                 // the driver escapes here
await driver.Session.StatusAsync();             // no diagnostic: the state is unknown, not known-unstarted
```

A driver captured by a lambda, a local function or a LINQ query that calls `StartAsync` or `StopAsync`, or that assigns to the variable, is treated the same way, because that code runs when its delegate is invoked or the query is enumerated, rather than where it is written. One that only issues commands does not suppress the rule.

BIDI020, BIDI021 and BIDI030 stop tracking an observer on the same terms: one mentioned anywhere but as a receiver, an assignment target, an operand of `==` or `!=`, a type test or a pattern that declares no variable, or the resource of a `using` statement — passed to a helper, returned, stored, given another name (by assignment, by `??` or `as`, or by a pattern such as `observer is EventObserver<T> alias`), returned from a lambda, or placed in a collection — one that receives a method the observer does not declare (a consumer's extension method), and one whose capture method is taken as a method group may have a capture session opened, closed, or read by code these rules cannot see, and so may a local that is given the observer. A call through a wrapped receiver (`observer!.StartCapturingTasks()`, `(observer).StopCapturingTasks()`, `observer?.GetCapturedTasks()`) is read as a call on the observer. BIDI020 also stops tracking an observer whose `StartCapturingTasks` or `StopCapturingTasks` is called inside a nested function, and BIDI030 one that a nested function starts, stops, waits on, or disposes; both stop tracking one that a nested function assigns to. Only the escaping name stops being tracked; other observers in the same method are still reported on.

**Runtime enforcement remains correct.** Code these rules cannot judge is still checked when it runs. The analyzers provide compile-time guidance where they can; they do not replace runtime validation. Each pattern fails in its own way:
- **Registering a module, event, or type info resolver after `StartAsync()` (BIDI001, BIDI002, BIDI003):** throws `InvalidOperationException`.
- **Executing a command before `StartAsync()` or after `StopAsync()` (BIDI009):** throws `WebDriverBiDiConnectionException`, because the transport is not connected.
- **Calling `StartAsync()` a second time (BIDI024):** throws `WebDriverBiDiConnectionException`, because the transport is already connected.
- **Using a driver after `DisposeAsync()` (BIDI029), an observer's capture members after disposing it (BIDI038), or a data collector's `GetCollectedEventData()` after disposing it (BIDI039):** throws `ObjectDisposedException`.
- **Using a transport or a connection after `DisposeAsync()` (BIDI040):** throws `ObjectDisposedException`, or, for a connection's `SendDataAsync`, `WebDriverBiDiConnectionException`.
- **Waiting for captured tasks without a capture session (BIDI020):** throws `InvalidOperationException`.
- **Starting a capture session while one is active (BIDI030):** throws `WebDriverBiDiException`.
- **Adding an observer for an event that is never subscribed (BIDI005):** throws nothing. The remote end never sends the event, so the observer is never called.
- **Subscribing before the observer is added (BIDI044):** throws nothing. Events that arrive in between are dispatched to no one.
- **Mutating a shared collection from overlapping handlers (BIDI045):** may throw `InvalidOperationException` or `ArgumentException` from the collection, or lose or corrupt entries without throwing.
- **A capture session that is never read (BIDI021):** throws nothing. The session stays active and the tasks it captures are never awaited, so a handler failure among them is reported only when `StopCapturingTasks()` or the observer's disposal ends the session.
- **A driver, transport or connection that is never disposed (BIDI041):** throws nothing. Its connection and the task reading from it stay open until the process ends.
- **A custom protocol type that no serializer context names, under native AOT or trimming (BIDI042):** the command that uses it fails with `WebDriverBiDiSerializationException`, and an event whose payload it is fails to deserialize and is handled as a protocol error, as `ProtocolErrorBehavior` directs.

## See Also

- [Common Pitfalls](../common-pitfalls.md): Detailed explanations of the issues the analyzers catch
- [Error Handling](error-handling.md): Transport error behavior and exception handling
- [API Design Guide](api-design.md): Command parameter patterns and timeout/cancellation
