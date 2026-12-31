// <copyright file="StateTrackingPathTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

/// <summary>
/// Tests that every rule that tracks the state of a local follows the same paths through a member. In each case CHANGE is
/// the call after which USE is a mistake: a use is reported only where every path that reaches it has made the change.
/// RESET undoes the change, or gives the local another object, as REBIND always does. RENEW gives it a new object in the state before the change, and PARENTHESIZED is REBIND with the target in parentheses.
/// </summary>
public class StateTrackingPathTests
{
    private const string CreateDriver = "BiDiDriver driver = new BiDiDriver();";

    private const string CreateObserver = "EventObserver<EntryAddedEventArgs> observer = source.Log.OnEntryAdded.AddObserver(e => { });";

    private static readonly TrackedState StopDriver = new($"{CreateDriver} await driver.StartAsync(text);", "driver.StopAsync()", "await driver.StartAsync(text)", "driver.Session.StatusAsync()");

    private static readonly TrackedState StartDriver = new(CreateDriver, "driver.StartAsync(text)", "await driver.StopAsync()", "driver.StartAsync(text)");

    private static readonly TrackedState DisposeDriver = new(CreateDriver, "driver.DisposeAsync()", null, "driver.StartAsync(text)");

    private static readonly TrackedState StopCapturing = new($"{CreateObserver} observer.StartCapturingTasks();", "observer.StopCapturingTasks()", "observer.StartCapturingTasks()", "observer.WaitForCapturedTasksAsync(1, TimeSpan.Zero)");

    private static readonly TrackedState StartCapturing = new(CreateObserver, "observer.StartCapturingTasks()", "observer.StopCapturingTasks()", "observer.StartCapturingTasks()");

    private static readonly TrackedState DisposeObserver = new(CreateObserver, "observer.Dispose()", null, "observer.StartCapturingTasks()");

    /// <summary>
    /// Gets the statements in which every path to the use has made the change.
    /// </summary>
    public static TheoryData<string> CertainStatements =>
    [
        "CHANGE; USE;",
        "CHANGE; if (flag) { USE; }",
        "CHANGE; if (flag) { } else { USE; }",
        "if (flag) { CHANGE; } else { CHANGE; } USE;",
        "CHANGE; if (flag) { } else if (kind == 0) { USE; }",
        "if (flag) { CHANGE; } else if (kind == 0) { CHANGE; } else { CHANGE; } USE;",
        "CHANGE; switch (kind) { case 0: USE; break; }",
        "switch (kind) { case 0: CHANGE; break; default: CHANGE; break; } USE;",
        "CHANGE; try { USE; } finally { }",
        "CHANGE; try { Other(); } catch (Exception) { USE; }",
        "CHANGE; try { Other(); } finally { USE; }",
        "try { CHANGE; } finally { } USE;",
        "try { Other(); } finally { CHANGE; } USE;",
        "try { CHANGE; } catch (Exception) { CHANGE; } USE;",
        "CHANGE; using (new MemoryStream()) { USE; }",
        "using (new MemoryStream()) { CHANGE; } USE;",
        "CHANGE; for (int i = 0; i < kind; i++) { USE; }",
        "CHANGE; foreach (char c in text) { USE; }",
        "CHANGE; while (flag) { USE; }",
        "CHANGE; do { USE; } while (flag);",
        "do { CHANGE; } while (flag); USE;",
        "while (flag) { CHANGE; USE; break; }",
        "CHANGE; { USE; }",
        "for (CALL; flag;) { } USE;",
        "CHANGE; for (USE, Other(); flag;) { }",
        "CHANGE; for (; flag; USE) { }",
        "CHANGE; Action nested = () => { }; USE;",
        "{ REDECLARE; } { SETUP; CHANGE; USE; }",
        "CHANGE; RENEW; CHANGE; USE;",
        "using (new System.Threading.CancellationTokenSource()) { CHANGE; } USE;",
        "using (System.Threading.CancellationTokenSource unrelated = new()) { CHANGE; } USE;",
        "try { Other(); CHANGE; } finally { while (flag) { Other(); } } USE;",
        "while (flag) { SETUP; CHANGE; USE; }",
        "do { SETUP; CHANGE; USE; } while (flag);",
        "for (int i = 0; i < kind; i++) { SETUP; CHANGE; USE; }",
        "foreach (char c in text) { SETUP; CHANGE; USE; }",
        "while (flag) { SETUP; if (kind == 0) { break; } if (kind == 1) { continue; } CHANGE; USE; }",
        "CHANGE; try { Other(); } catch (Exception) { if (flag) { return; } Other(); } finally { USE; }",
        "CHANGE; switch (kind) { default: USE; break; case 0 when flag: break; }",
        "CHANGE; switch (kind) { case 0: case 1 when flag: USE; break; }",
        "CHANGE; switch (kind) { case 0 when flag: break; } USE;",
    ];

    /// <summary>
    /// Gets the statements in which some path to the use has not made the change.
    /// </summary>
    public static TheoryData<string> UncertainStatements =>
    [
        "CHANGE; PARENTHESIZED; USE;",
        "if (flag) { CHANGE; } USE;",
        "if (flag) { } else { CHANGE; } USE;",
        "if (flag) { CHANGE; return; } USE;",
        "if (flag) { CHANGE; } else { USE; }",
        "if (flag) { CHANGE; } else if (kind == 0) { CHANGE; } USE;",
        "if (flag) { CHANGE; } else if (kind == 0) { } else { CHANGE; } USE;",
        "if (flag) { CHANGE; } else if (kind == 0) { USE; } else { CHANGE; }",
        "CHANGE; if (flag) { } else if (kind == 0) { RESET; } else { } USE;",
        "switch (kind) { case 0: CHANGE; break; } USE;",
        "switch (kind) { case 0: CHANGE; break; default: break; } USE;",
        "switch (kind) { case 0: CHANGE; break; default: USE; break; }",
        "switch (kind) { case 0: if (flag) { break; } CHANGE; break; default: CHANGE; break; } USE;",
        "try { CHANGE; } catch (Exception) { USE; }",
        "try { CHANGE; } finally { USE; }",
        "try { CHANGE; } catch (Exception) { } USE;",
        "try { Other(); } catch (Exception) { CHANGE; } USE;",
        "for (int i = 0; i < kind; i++) { CHANGE; } USE;",
        "foreach (char c in text) { CHANGE; } USE;",
        "while (flag) { CHANGE; } USE;",
        "while (true) { if (flag) { break; } CHANGE; break; } USE;",
        "do { if (flag) { continue; } CHANGE; } while (kind == 0); USE;",
        "Action nested = () => { }; USE;",
        "Action nested = () => { CALL; }; USE;",
        "while (flag) { SETUP; if (kind == 0) { CHANGE; continue; } USE; }",
        "for (; flag; CALL) { } USE;",
        "for (; flag; CALL) { if (kind == 0) { USE; } }",
        "CHANGE; RESET; USE;",
        "CHANGE; if (flag) { RESET; } USE;",
        "CHANGE; if (flag) { } else { RESET; } USE;",
        "CHANGE; switch (kind) { case 0: RESET; break; } USE;",
        "CHANGE; switch (kind) { case 0: RESET; break; default: break; } USE;",
        "CHANGE; try { Other(); } catch (Exception) { RESET; } USE;",
        "CHANGE; try { Other(); } catch (Exception) { RESET; } finally { USE; }",
        "CHANGE; try { RESET; } catch (Exception) { USE; }",
        "CHANGE; try { RESET; } finally { USE; }",
        "CHANGE; try { Other(); } finally { RESET; } USE;",
        "CHANGE; try { Other(); } finally { while (flag) { RESET; } } USE;",
        "try { Other(); CHANGE; } finally { while (flag) { RESET; } } USE;",
        "CHANGE; using (new MemoryStream()) { RESET; } USE;",
        "CHANGE; for (int i = 0; i < kind; i++) { RESET; } USE;",
        "CHANGE; for (int i = 0; i < kind; i++) { if (flag) { USE; } RESET; }",
        "CHANGE; for (int i = 0; i < kind; RESET) { if (flag) { USE; } }",
        "CHANGE; foreach (char c in text) { if (flag) { USE; } RESET; }",
        "CHANGE; while (true) { if (flag) { RESET; break; } if (kind == 0) { break; } } USE;",
        "CHANGE; while (flag) { if (kind == 0) { RESET; continue; } Other(); } USE;",
        "CHANGE; while (flag) { if (kind == 0) { RESET; continue; } if (kind == 1) { USE; } }",
        "CHANGE; do { if (kind == 0) { RESET; continue; } } while (flag); USE;",
        "CHANGE; Func<Task> nested = async () => { USE; };",
        "CHANGE; try { Other(); } catch (Exception) { RESET; if (flag) { return; } CHANGE; } finally { USE; }",
        "CHANGE; try { Other(); } catch (Exception) when (flag) { RESET; if (kind == 0) { throw; } CHANGE; } catch (Exception) { } finally { USE; }",
        "CHANGE; switch (kind) { case 0 when (REBIND) is null: break; case 1: USE; break; }",
        "CHANGE; switch (kind) { default: USE; break; case 0 when (REBIND) is null: break; }",
        "CHANGE; switch (kind) { case 0: case 1 when (REBIND) is null: USE; break; }",
        "CHANGE; switch (kind) { case 0 when (REBIND) is null: CHANGE; break; } USE;",
        "{ SETUP; CHANGE; } { REDECLARE; USE; }",
        "{ SETUP; CHANGE; } { REDECLARE; Take(ref LOCAL); USE; }",
        "{ SETUP; CHANGE; } if (flag) { REDECLARE; Take(ref LOCAL); USE; }",
        "{ SETUP; CHANGE; } if (flag) { } else { REDECLARE; Take(ref LOCAL); USE; }",
        "{ SETUP; CHANGE; } switch (kind) { case 0: { REDECLARE; Take(ref LOCAL); USE; break; } }",
        "{ SETUP; CHANGE; } try { REDECLARE; Take(ref LOCAL); USE; } catch (Exception) { }",
        "{ SETUP; CHANGE; } try { Other(); } catch (Exception) { REDECLARE; Take(ref LOCAL); USE; } finally { }",
        "{ SETUP; CHANGE; } while (flag) { REDECLARE; Take(ref LOCAL); USE; }",
        "{ SETUP; CHANGE; } while (flag) { if (kind == 0) { REDECLARE; Take(ref LOCAL); USE; continue; } Other(); }",
        "{ SETUP; CHANGE; } while (flag) { if (kind == 0) { REDECLARE; Take(ref LOCAL); USE; break; } Other(); }",
    ];

    /// <summary>
    /// Gets the statements with the change or the use inside an expression in which every path to the use has made the
    /// change.
    /// </summary>
    public static TheoryData<string> CertainExpressions =>
    [
        "CHANGE; bool done = USE.IsCompleted ? flag : false;",
        "CHANGE; bool done = flag ? USE.IsCompleted : false;",
        "CHANGE; bool done = flag ? false : USE.IsCompleted;",
        "CHANGE; bool done = USE.IsCompleted && flag;",
        "CHANGE; bool done = flag && USE.IsCompleted;",
        "CHANGE; bool done = flag || USE.IsCompleted;",
        "CHANGE; object result = text ?? (object)(USE);",
        "CHANGE; object result = text; result ??= (USE);",
        "CHANGE; bool done = USE.IsCompleted switch { _ => flag };",
        "CHANGE; bool done = kind switch { 0 => USE.IsCompleted, _ => false };",
        "CHANGE; bool done = kind switch { 0 => false, _ => USE.IsCompleted };",
        "CHANGE; bool done = kind switch { 0 when USE.IsCompleted => true, _ => false };",
        "CHANGE; if (USE.IsCompleted) { }",
        "CHANGE; switch (USE.IsCompleted) { default: break; }",
        "CHANGE; switch (kind) { case 0 when USE.IsCompleted: break; }",
        "CHANGE; try { Other(); } catch (Exception) when (USE.IsCompleted) { }",
        "CHANGE; for (int i = USE.GetHashCode(); i < kind; i++) { }",
        "CHANGE; for (int i = 0; USE.IsCompleted; i++) { }",
        "CHANGE; for (int i = 0; i < kind; i += USE.GetHashCode()) { }",
        "CHANGE; foreach (char c in USE.ToString()) { }",
        "CHANGE; while (USE.IsCompleted) { }",
        "CHANGE; do { } while (USE.IsCompleted);",
        "bool done = CALL.IsCompleted ? flag : false; USE;",
        "bool done = flag ? CALL.IsCompleted : CALL.IsCompleted; USE;",
        "bool done = CALL.IsCompleted && flag; USE;",
        "bool done = flag == CALL.IsCompleted; USE;",
        "bool done = CALL.IsCompleted switch { _ => flag }; USE;",
        "bool done = kind switch { 0 => CALL.IsCompleted, _ => CALL.IsCompleted }; USE;",
        "if (CALL.IsCompleted) { } USE;",
        "if (flag) { CHANGE; } else if (CALL.IsCompleted) { } USE;",
        "switch (CALL.IsCompleted) { default: break; } USE;",
        "while (CALL.IsCompleted) { } USE;",
        "do { } while (CALL.IsCompleted); USE;",
        "for (int i = CALL.GetHashCode(); i < kind; i++) { } USE;",
        "foreach (char c in CALL.ToString()) { } USE;",
        "CHANGE; while (flag && USE.IsCompleted) { Other(); }",
        "CHANGE; for (; flag && USE.IsCompleted;) { Other(); }",
        "CHANGE; while (USE.IsCompleted) { RESET; }",
        "CHANGE; bool done = kind switch { 0 when flag => false, _ => USE.IsCompleted };",
        "switch (kind) { case 0 when CALL.IsCompleted: USE; break; }",
    ];

    /// <summary>
    /// Gets the statements with the change inside an expression in which some path to the use has not made the change.
    /// </summary>
    public static TheoryData<string> UncertainExpressions =>
    [
        "bool done = flag ? CALL.IsCompleted : false; USE;",
        "bool done = flag ? false : CALL.IsCompleted; USE;",
        "bool done = flag && CALL.IsCompleted; USE;",
        "if (flag) { } else if (CALL.IsCompleted) { } USE;",
        "bool done = flag || CALL.IsCompleted; USE;",
        "object result = text ?? (object)CALL; USE;",
        "object result = text; result ??= CALL; USE;",
        "bool done = kind switch { 0 => CALL.IsCompleted, _ => false }; USE;",
        "bool done = kind switch { 0 => false, _ => CALL.IsCompleted }; USE;",
        "for (int i = 0; i < kind; i += CALL.GetHashCode()) { } USE;",
        "CHANGE; LOCAL ??= Create(); USE;",
        "CHANGE; bool done = flag && (LOCAL = Create()) is not null; USE;",
        "CHANGE; bool done = flag ? (LOCAL = Create()) is null : false; USE;",
        "CHANGE; bool done = kind switch { 0 => (LOCAL = Create()) is null, _ => false }; USE;",
        "switch (kind) { case 0 when CALL.IsCompleted: case 1: USE; break; }",
        "switch (kind) { case 0 when CALL.IsCompleted: break; } USE;",
        "CHANGE; bool done = kind switch { 0 when (LOCAL = Create()) is null => false, _ => USE.IsCompleted };",
        "{ SETUP; CHANGE; } { bool done = flag ? (object)source is BiDiDriver LOCAL && USE.IsCompleted : false; }",
        "{ SETUP; CHANGE; } { bool done = flag ? false : (object)source is BiDiDriver LOCAL && USE.IsCompleted; }",
        "{ SETUP; CHANGE; } { bool done = flag && (object)source is BiDiDriver LOCAL && USE.IsCompleted; }",
        "{ SETUP; CHANGE; } { bool done = (object)source switch { BiDiDriver LOCAL => USE.IsCompleted, _ => false }; }",
    ];

    /// <summary>
    /// Gets the statements in which the use is in a part of a loop condition that may first run after an iteration, which
    /// undoes the change.
    /// </summary>
    public static TheoryData<string> UncertainConditions =>
    [
        "CHANGE; while (flag && USE.IsCompleted) { RESET; }",
        "CHANGE; while (flag || USE.IsCompleted) { RESET; }",
        "CHANGE; for (; flag && USE.IsCompleted;) { RESET; }",
        "CHANGE; for (; flag && USE.IsCompleted; Other()) { if (kind == 0) { RESET; continue; } }",
        "CHANGE; do { RESET; } while (flag && USE.IsCompleted);",
    ];

    /// <summary>
    /// Gets the statements in which the arguments of a call, or the value of an assignment, use the driver before the call
    /// or the assignment changes its state, or the variable that holds it.
    /// </summary>
    public static TheoryData<string> CommandsEvaluatedBeforeTheChange =>
    [
        "await driver.StartAsync(text); await driver.StopAsync(new CancellationToken((await driver.Session.StatusAsync()) is null));",
        "await driver.StartAsync(text); driver = new BiDiDriver(TimeSpan.FromSeconds((await driver.Session.StatusAsync()).Message.Length));",
        "await driver.StartAsync(text); await driver.Session.StatusAsync(null, TimeSpan.FromSeconds((driver = new BiDiDriver()).GetHashCode()));",
        "await driver.Session.StatusAsync(null, TimeSpan.FromSeconds(driver.StartAsync(text).Id));",
        "WebDriverBiDi.Session.SessionModule session = driver.Session; Take(ref session); await session.StatusAsync();",
    ];

    /// <summary>
    /// Gets the statements in which a start is evaluated before a call or an assignment that leaves the variable holding a
    /// driver that is not started.
    /// </summary>
    public static TheoryData<string> StartsEvaluatedBeforeTheChange =>
    [
        "await driver.StopAsync(new CancellationToken(driver.StartAsync(text).IsCompleted)); await driver.StartAsync(text);",
        "driver = new BiDiDriver(TimeSpan.FromSeconds(driver.StartAsync(text).Id)); await driver.StartAsync(text);",
        "await driver.StartAsync((driver = new BiDiDriver()).ToString()); await driver.StartAsync(text);",
        "await driver.StartAsync(text); switch (kind) { case 0 when driver.StopAsync().IsCompleted: await driver.StartAsync(text); break; } await driver.StartAsync(text);",
    ];

    /// <summary>
    /// Gets the statements in which a wait is evaluated before the observer is replaced, or the replacement may be skipped.
    /// </summary>
    public static TheoryData<string> WaitsWithAnOpenSession =>
    [
        "observer.StartCapturingTasks(); observer = source.Log.OnEntryAdded.AddObserver(e => { }, description: observer.WaitForCapturedTasksAsync(1, TimeSpan.Zero).ToString());",
        "observer.StartCapturingTasks(); bool done = flag && (observer = source.Log.OnEntryAdded.AddObserver(e => { })) is null; await observer.WaitForCapturedTasksAsync(1, TimeSpan.Zero);",
    ];

    /// <summary>
    /// Gets the statements in which a test of <c>IsStarted</c> guards the use, and whether the driver is started there:
    /// <see langword="null"/> where the test settles neither.
    /// </summary>
    public static TheoryData<string, bool?> StartedStateTests => new()
    {
        { "if (driver.IsStarted) { USE; }", true },
        { "if (driver.IsStarted) { } else { USE; }", false },
        { "if (!driver.IsStarted) { USE; }", false },
        { "if (!driver.IsStarted) { } else { USE; }", true },
        { "if (driver.IsStarted) { } else if (flag) { USE; }", false },
        { "if (flag) { } else if (driver.IsStarted) { USE; }", true },
        { "if (flag) { } else if (driver.IsStarted) { } else { USE; }", false },
        { "if ((!(driver.IsStarted))) { USE; }", false },
        { "if ((!(driver.IsStarted))) { } else { USE; }", true },
        { "if (driver.IsStarted == true) { USE; }", true },
        { "if (driver.IsStarted == true) { } else { USE; }", false },
        { "if (driver.IsStarted == false) { USE; }", false },
        { "if (driver.IsStarted == false) { } else { USE; }", true },
        { "if (driver.IsStarted != true) { USE; }", false },
        { "if (driver.IsStarted != true) { } else { USE; }", true },
        { "if (driver.IsStarted != false) { USE; }", true },
        { "if (driver.IsStarted != false) { } else { USE; }", false },
        { "if (driver.IsStarted is true) { USE; }", true },
        { "if (driver.IsStarted is true) { } else { USE; }", false },
        { "if (driver.IsStarted is false) { USE; }", false },
        { "if (driver.IsStarted is false) { } else { USE; }", true },
        { "if (driver.IsStarted is not true) { USE; }", false },
        { "if (driver.IsStarted is not true) { } else { USE; }", true },
        { "if (driver.IsStarted is not false) { USE; }", true },
        { "if (driver.IsStarted is not false) { } else { USE; }", false },
        { "if (driver!.IsStarted) { USE; }", true },
        { "if (driver!.IsStarted) { } else { USE; }", false },
        { "bool done = driver.IsStarted ? USE.IsCompleted : false;", true },
        { "bool done = driver.IsStarted ? false : USE.IsCompleted;", false },
        { "bool done = driver.IsStarted && USE.IsCompleted;", true },
        { "bool done = driver.IsStarted || USE.IsCompleted;", false },
        { "while (driver.IsStarted) { USE; }", true },
        { "while (driver.IsStarted) { Other(); } USE;", false },
        { "do { Other(); } while (driver.IsStarted); USE;", false },
        { "for (; driver.IsStarted;) { USE; }", true },
        { "for (; driver.IsStarted;) { Other(); } USE;", false },
        { "try { Other(); } catch (Exception) when (driver.IsStarted) { USE; }", true },
        { "bool done = kind switch { 0 when driver.IsStarted => USE.IsCompleted, _ => false };", true },
        { "bool done = !driver.IsStarted ? USE.IsCompleted : false;", false },
        { "bool done = !driver.IsStarted ? false : USE.IsCompleted;", true },
        { "bool done = !driver.IsStarted && USE.IsCompleted;", false },
        { "bool done = !driver.IsStarted || USE.IsCompleted;", true },
        { "while (!driver.IsStarted) { USE; }", false },
        { "while (!driver.IsStarted) { Other(); } USE;", true },
        { "do { Other(); } while (!driver.IsStarted); USE;", true },
        { "for (; !driver.IsStarted;) { USE; }", false },
        { "for (; !driver.IsStarted;) { Other(); } USE;", true },
        { "try { Other(); } catch (Exception) when (!driver.IsStarted) { USE; }", false },
        { "bool done = kind switch { 0 when !driver.IsStarted => USE.IsCompleted, _ => false };", false },
        { "while (driver.IsStarted) { if (flag) { USE; } else { await driver.StopAsync(); } }", true },
        { "while (!driver.IsStarted) { if (flag) { USE; } else { await driver.StartAsync(text); } }", false },
        { "if (driver.IsStarted && flag) { USE; }", null },
        { "if (driver.IsStarted == flag) { USE; }", null },
        { "if (driver is { IsStarted: true }) { USE; }", null },
        { "if (driver?.IsStarted == true) { USE; }", null },
        { "switch (driver.IsStarted) { case true: USE; break; }", null },
        { "switch (kind) { case 0 when driver.IsStarted: USE; break; }", null },
        { "bool done = driver.IsStarted switch { true => USE.IsCompleted, _ => false };", null },
    };

    /// <summary>
    /// Gets the statements in which the driver may be started at the command, or is no longer the one that was not.
    /// </summary>
    public static TheoryData<string> PossiblyStartedDrivers =>
    [
        "try { Other(); } catch (Exception) { await driver.StartAsync(text); } finally { await driver.Session.StatusAsync(); }",
        "driver ??= Create(); await driver.Session.StatusAsync();",
        "switch (kind) { case 0 when driver.StartAsync(text).IsCompleted: await driver.StopAsync(); break; } await driver.Session.StatusAsync();",
        "driver = Create(); await driver.Session.StatusAsync();",
        "driver = new SelfStartingDriver(); await driver.Session.StatusAsync();",
        "PropertyStartedDriver other = new PropertyStartedDriver(); await other.Started; await other.Session.StatusAsync();",
        "PropertyStartedDriver other = new PropertyStartedDriver(); await (other?.Started ?? Task.CompletedTask); await other.Session.StatusAsync();",
        "{ BiDiDriver inner = new BiDiDriver(); } bool done = (object)source switch { BiDiDriver inner => inner.Session.StatusAsync().IsCompleted, _ => false };",
    ];

    /// <summary>
    /// Tests a use guarded by a test of <c>IsStarted</c>, which settles the state whatever it was before.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <param name="isStarted">Whether the driver is started at the use, or <see langword="null"/> if that is not known.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(StartedStateTests))]
    public async Task UseGuardedByATestOfIsStarted_IsJudgedByWhatTheTestSettles(string body, bool? isStarted)
    {
        foreach (string setup in new[] { StartDriver.Setup, StopDriver.Setup })
        {
            await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(StopDriver with { Setup = setup }, body, isStarted == false);
            await VerifyAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(StartDriver with { Setup = setup }, body, isStarted == true);
        }
    }

    /// <summary>
    /// Tests that the condition of a <c>do</c> loop, which is first tested after the body, does not settle the state for
    /// the first iteration.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UseInADoLoop_IsNotJudgedByTheLoopCondition()
    {
        await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(StopDriver, "do { USE; } while (!driver.IsStarted);", false);
        await VerifyAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(StartDriver, "do { USE; } while (driver.IsStarted);", false);
    }

    /// <summary>
    /// Tests a command on a driver that may be started.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(PossiblyStartedDrivers))]
    public async Task CommandOnADriverThatMayBeStarted_DoesNotReportDiagnostic(string body)
    {
        await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(StopDriver with { Setup = StartDriver.Setup }, body, false);
    }

    /// <summary>
    /// Tests a use in a part of a loop condition that may be skipped until an iteration has undone the change.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(UncertainConditions))]
    public async Task UseInAConditionFirstReachedAfterAnIteration_IsReportedByNoRule(string body)
    {
        await VerifyDriverRulesAsync(body, false);
        await VerifyAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(StopCapturing, body, false);
    }

    /// <summary>
    /// Tests that arguments and assigned values are judged before the call or the assignment they belong to.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(CommandsEvaluatedBeforeTheChange))]
    public async Task CommandEvaluatedBeforeTheChange_DoesNotReportDiagnostic(string body)
    {
        await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(StopDriver with { Setup = StartDriver.Setup }, body, false);
    }

    /// <summary>
    /// Tests that a start is not a duplicate of one evaluated before the driver was stopped or replaced.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(StartsEvaluatedBeforeTheChange))]
    public async Task StartAfterOneEvaluatedBeforeTheChange_DoesNotReportDiagnostic(string body)
    {
        await VerifyAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(StartDriver, body, false);
    }

    /// <summary>
    /// Tests a wait for which a session is open.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(WaitsWithAnOpenSession))]
    public async Task WaitWithAnOpenSession_DoesNotReportDiagnostic(string body)
    {
        await VerifyAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(StopCapturing with { Setup = CreateObserver }, body, false);
    }

    /// <summary>
    /// Tests that neither rule judges an observer once the code has read <c>IsCapturing</c>, which may decide what it does
    /// next, and that both still judge what comes before.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <param name="isReported">Whether the use is reported.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("CHANGE; if (!observer.IsCapturing) { USE; }", false)]
    [InlineData("CHANGE; if (observer.IsCapturing) { USE; }", false)]
    [InlineData("CHANGE; if (observer.IsCapturing == flag) { return; } USE;", false)]
    [InlineData("CHANGE; while (observer!.IsCapturing) { Other(); } USE;", false)]
    [InlineData("CHANGE; if (observer?.IsCapturing == true) { return; } USE;", false)]
    [InlineData("CHANGE; if (observer is { IsCapturing: true }) { return; } USE;", false)]
    [InlineData("CHANGE; bool isCapturing = observer.IsCapturing; if (isCapturing) { return; } USE;", false)]
    [InlineData("CHANGE; USE; if (observer.IsCapturing) { return; }", true)]
    [InlineData("CHANGE; if (observer.Id == text) { return; } USE;", true)]
    [InlineData("CHANGE; if (observer is { Id: null }) { return; } USE;", true)]
    public async Task UseAfterATestOfIsCapturing_IsNotReported(string body, bool isReported)
    {
        await VerifyAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(StopCapturing, body, isReported);
        await VerifyAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(StartCapturing, body, isReported);
    }

    /// <summary>
    /// Tests that a <c>when</c> clause that reads <c>IsStarted</c> and is false settles the state for the sections and
    /// arms tried after it.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("switch (kind) { case 0 when driver.IsStarted: break; default: USE; break; }")]
    [InlineData("bool done = kind switch { 0 when driver.IsStarted => false, _ => USE.IsCompleted };")]
    public async Task UseAfterAFailedTestOfIsStarted_IsJudgedByWhatTheTestSettles(string body)
    {
        await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(StopDriver with { Setup = StartDriver.Setup }, body, true);
        await VerifyAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(StartDriver with { Setup = StopDriver.Setup }, body, false);
    }

    /// <summary>
    /// Tests a use that every path reaches after the change.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(CertainStatements))]
    public async Task UseAfterTheChangeOnEveryPath_IsReportedByEveryRule(string body)
    {
        await VerifyDriverRulesAsync(body, true);
        await VerifyObserverRulesAsync(body, true);
    }

    /// <summary>
    /// Tests a use that some path reaches without the change.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(UncertainStatements))]
    public async Task UseThatSomePathReachesWithoutTheChange_IsReportedByNoRule(string body)
    {
        await VerifyDriverRulesAsync(body, false);
        await VerifyObserverRulesAsync(body, false);
    }

    /// <summary>
    /// Tests a change or a use inside an expression, where every path to the use has made the change. Of the calls on an
    /// observer only the wait for captured tasks returns something.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(CertainExpressions))]
    public async Task ExpressionAfterTheChangeOnEveryPath_IsReportedByEveryDriverRule(string body)
    {
        await VerifyDriverRulesAsync(body, true);
        if (body.StartsWith("CHANGE;"))
        {
            await VerifyAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(StopCapturing, body, true);
        }
    }

    /// <summary>
    /// Tests a change inside an expression that does not always evaluate it.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(UncertainExpressions))]
    public async Task ChangeInAnExpressionThatMayBeSkipped_IsReportedByNoDriverRule(string body)
    {
        await VerifyDriverRulesAsync(body, false);
    }

    private static async Task VerifyDriverRulesAsync(string body, bool isReported, CompilerDiagnostics compilerDiagnostics = CompilerDiagnostics.Errors)
    {
        await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(StopDriver, body, isReported, compilerDiagnostics);
        await VerifyAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(StartDriver, body, isReported, compilerDiagnostics);
        await VerifyAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(DisposeDriver, body, isReported, compilerDiagnostics);
    }

    private static async Task VerifyObserverRulesAsync(string body, bool isReported, CompilerDiagnostics compilerDiagnostics = CompilerDiagnostics.Errors)
    {
        await VerifyAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>(StopCapturing, body, isReported, compilerDiagnostics);
        await VerifyAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(StartCapturing, body, isReported, compilerDiagnostics);
        await VerifyAsync<BiDiDriver038_ObserverUseAfterDisposalAnalyzer>(DisposeObserver, body, isReported, compilerDiagnostics);
    }

    private static async Task VerifyAsync<TAnalyzer>(TrackedState state, string body, bool isReported, CompilerDiagnostics compilerDiagnostics = CompilerDiagnostics.Errors)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        await VerifyAsync<TAnalyzer>(state, body, state.Rebinding, isReported, compilerDiagnostics);
        if (body.Contains("RESET") && state.Undo is not null)
        {
            await VerifyAsync<TAnalyzer>(state, body, state.Undo, isReported, compilerDiagnostics);
        }
    }

    private static async Task VerifyAsync<TAnalyzer>(TrackedState state, string body, string reset, bool isReported, CompilerDiagnostics compilerDiagnostics = CompilerDiagnostics.Errors)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        string markedUse = isReported ? $"{{|#0:{state.Use}|}}" : state.Use;
        string setup = body.Contains("SETUP;") ? string.Empty : state.Setup;

        // As a statement of its own a call is awaited where it returns a task; inside an expression it is not.
        string code = body.Replace("SETUP;", state.Setup)
            .Replace("REDECLARE", state.Redeclaration)
            .Replace("LOCAL", state.Setup.StartsWith(CreateDriver) ? "driver" : "observer")
            .Replace("RENEW;", state.Setup.Replace("BiDiDriver driver", "driver").Replace("EventObserver<EntryAddedEventArgs> observer", "observer"))
            .Replace("RESET", reset)
            .Replace("REBIND", state.Rebinding)
            .Replace("PARENTHESIZED", $"({state.Rebinding.Replace(" = ", ") = ")}")
            .Replace("CHANGE;", $"{(state.IsChangeAwaited ? "await " : string.Empty)}{state.Change};")
            .Replace("CALL", state.Change)
            .Replace("USE;", $"{(state.Use.Contains("Async(") ? "await " : string.Empty)}{markedUse};")
            .Replace("USE", markedUse);
        RealAssemblyAnalyzerTest<TAnalyzer> test = new()
        {
            CompilerDiagnostics = compilerDiagnostics,
            TestCode = $$"""
                using System;
                using System.IO;
                using System.Threading;
                using System.Threading.Tasks;
                using WebDriverBiDi;
                using WebDriverBiDi.Log;

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver source, bool flag, int kind, string text)
                    {
                        {{setup}}
                        {{code}}
                        await Task.Yield();
                    }

                    private static void Other() { }

                    private static void Take<T>(ref T value) { }

                    private static BiDiDriver Create() => new BiDiDriver();

                    private static EventObserver<EntryAddedEventArgs> CreateObserver(BiDiDriver source) => source.Log.OnEntryAdded.AddObserver(e => { });
                }

                public class PropertyStartedDriver : BiDiDriver
                {
                    public Task Started => this.StartAsync(string.Empty);
                }

                public class SelfStartingDriver : BiDiDriver
                {
                    public SelfStartingDriver()
                    {
                        this.StartAsync(string.Empty).GetAwaiter().GetResult();
                    }
                }
                """,
        };
        if (isReported)
        {
            DiagnosticDescriptor descriptor = new TAnalyzer().SupportedDiagnostics[0];
            test.ExpectedDiagnostics.Add(new DiagnosticResult(descriptor.Id, descriptor.DefaultSeverity).WithLocation(0));
        }

        try
        {
            await test.RunAsync(TestContext.Current.CancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            Assert.Fail($"{typeof(TAnalyzer).Name}: {code}{Environment.NewLine}{ex.Message}");
        }
    }

    /// <summary>
    /// The calls that make up a case for one rule.
    /// </summary>
    /// <param name="Setup">The statements that create the object and bring it to the state before the change.</param>
    /// <param name="Change">The call that makes the use a mistake.</param>
    /// <param name="Undo">The statement that undoes the change, or <see langword="null"/> if nothing does.</param>
    /// <param name="Use">The call that is reported after the change.</param>
    private sealed record TrackedState(string Setup, string Change, string? Undo, string Use)
    {
        /// <summary>
        /// Gets a value indicating whether the change returns a task.
        /// </summary>
        public bool IsChangeAwaited => this.Change.Contains("Async(");

        /// <summary>
        /// Gets the statement that gives the local an object whose state is not known.
        /// </summary>
        public string Rebinding => this.Setup.StartsWith(CreateDriver) ? "driver = Create()" : "observer = CreateObserver(source)";

        /// <summary>
        /// Gets the declaration, for another scope, of a local of the same name that holds an object whose state is not known.
        /// </summary>
        public string Redeclaration => this.Setup.StartsWith(CreateDriver) ? "BiDiDriver driver = Create()" : "EventObserver<EntryAddedEventArgs> observer = CreateObserver(source)";
    }

    /// <summary>
    /// Tests that a chain of conditions far longer than the stack could hold as nested calls is walked, and in order: what
    /// its first operand does holds for the code after it.
    /// </summary>
    /// <param name="logicalOperator">The operator that joins the conditions.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("||")]
    [InlineData("&&")]
    public async Task VeryLongChainOfConditions_IsWalked(string logicalOperator)
    {
        string chain = string.Join($" {logicalOperator} ", Enumerable.Range(0, 1500).Select(index => $"count == {index}"));
        string CreateSource(string first, string last) => $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(string url, int count)
                {
                    BiDiDriver driver = new BiDiDriver();
                    bool result = {{first}}.IsCompleted {{logicalOperator}} {{chain}};
                    {{last}};
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(
            CreateSource("driver.StopAsync()", "await {|#0:driver.Session.StatusAsync()|}"),
            new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StatusAsync"));
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver002_EventRegistrationAfterStartAnalyzer>(
            CreateSource("driver.StartAsync(url)", "{|#0:driver.RegisterEvent<string>(\"custom.event\", async e => { })|}"),
            new DiagnosticResult(BiDiDriver002_EventRegistrationAfterStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("custom.event"));
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(
            CreateSource("driver.DisposeAsync()", "await {|#0:driver.StartAsync(url)|}"),
            new DiagnosticResult(BiDiDriver029_DriverUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StartAsync", "driver"));
    }

    /// <summary>
    /// Tests that an <c>else if</c> chain far longer than the stack could hold as nested calls is walked by every rule.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task VeryLongElseIfChain_IsWalkedByEveryRule()
    {
        string chain = string.Concat(Enumerable.Range(0, 1500).Select(index => $"if (kind == {index}) {{ CHANGE; }} else "));

        await VerifyDriverRulesAsync(chain + "{ CHANGE; } USE;", true);
        await VerifyObserverRulesAsync(chain + "{ CHANGE; } USE;", true);
    }

    /// <summary>
    /// Tests that every rule follows a deeply nested member, up to the depth from which a member is not walked at all.
    /// </summary>
    /// <param name="open">What opens each level.</param>
    /// <param name="close">What closes each level.</param>
    /// <param name="levels">The number of levels.</param>
    /// <param name="isWalked">Whether the member is walked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (flag) ", "", 99, true)]
    [InlineData("if (flag) ", "", 100, false)]
    [InlineData("{ ", "} ", 99, true)]
    [InlineData("{ ", "} ", 100, false)]
    [InlineData("if (flag || flag) { ", "} else { Other(); } ", 90, true)]
    [InlineData("flag = flag ? flag : flag; ", "", 200, true)]
    public async Task DeeplyNestedMember_IsWalkedByEveryRuleUpToALimit(string open, string close, int levels, bool isWalked)
    {
        string body = $"{string.Concat(Enumerable.Repeat(open, levels))}Other(); {string.Concat(Enumerable.Repeat(close, levels))}CHANGE; USE;";

        await VerifyDriverRulesAsync(body, isWalked);
        await VerifyObserverRulesAsync(body, isWalked);
    }

    /// <summary>
    /// Tests that every rule walks <c>finally</c> blocks nested deeply enough that following each way into each block
    /// separately would never end, both where a <c>break</c> stays inside its block and where it wrongly leaves it, as
    /// it can while code is being typed.
    /// </summary>
    /// <param name="open">What opens each level.</param>
    /// <param name="close">What closes each level.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("try { Other(); } finally { ", "} ")]
    [InlineData("while (flag) { try { if (flag) { break; } Other(); } finally { ", "} } ")]
    [InlineData("try { if (flag) { break; } Other(); } finally { ", "} ")]
    public async Task DeeplyNestedFinallyBlocks_AreWalkedByEveryRule(string open, string close)
    {
        string nested = string.Concat(Enumerable.Repeat(open, 40)) + string.Concat(Enumerable.Repeat(close, 40));
        string body = $"while (flag) {{ {nested} }} CHANGE; USE;";

        // Without a limit, a walk that never ends would hold up the whole run instead of failing here.
        async Task VerifyAllRulesAsync()
        {
            await VerifyDriverRulesAsync(body, true, CompilerDiagnostics.None);
            await VerifyObserverRulesAsync(body, true, CompilerDiagnostics.None);
        }

        await Task.Run(VerifyAllRulesAsync, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(5), TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a use of a disposed driver is reported as that, and not also as one of a driver that is started, or
    /// is not.
    /// </summary>
    /// <param name="body">The statements that dispose the driver.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await driver.DisposeAsync();")]
    [InlineData("await ((IAsyncDisposable)driver).DisposeAsync();")]
    [InlineData("await using (driver) { }")]
    [InlineData("await using ((driver)) { Other(); }")]
    [InlineData("try { await driver.DisposeAsync(); } catch (Exception) { USE; }")]
    [InlineData("try { Other(); } catch (Exception) { await driver.DisposeAsync(); throw; } finally { USE; }")]
    public async Task UseOfADisposedDriver_IsNotReportedByTheRulesOnStarting(string body)
    {
        foreach (string setup in new[] { CreateDriver, $"{CreateDriver} await driver.StartAsync(text);", $"{CreateDriver} await driver.StartAsync(text); await driver.StopAsync();" })
        {
            foreach (string use in new[] { "await driver.StartAsync(text)", "await driver.Session.StatusAsync()", "driver.RegisterEvent<string>(\"custom.event\", async e => { })", "driver.RegisterModule(new CustomModule(driver))", "driver.RegisterTypeInfoResolver(null!)" })
            {
                bool usesInside = body.Contains("USE");
                await VerifyRulesOnStartingAsync($"{setup} {body.Replace("USE", use)} {(usesInside ? string.Empty : use + ";")}");
            }
        }
    }

    /// <summary>
    /// Tests that a <c>using</c> statement ends the tracking only of the driver it disposes.
    /// </summary>
    /// <param name="usingStatement">The statement.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await using (BiDiDriver other = new BiDiDriver()) { }")]
    [InlineData("await using (source) { }")]
    [InlineData("await using (CreateUnrelated()) { }")]
    public async Task UseAfterAUsingOfAnotherObject_IsStillReported(string usingStatement)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(
            CreateDisposalSource($"{CreateDriver} await driver.StartAsync(text); {usingStatement} await {{|#0:driver.StartAsync(text)|}};"),
            new DiagnosticResult(BiDiDriver024_DuplicateStartAsyncAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0));
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(
            CreateDisposalSource($"{CreateDriver} {usingStatement} await {{|#0:driver.Session.StatusAsync()|}};"),
            new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StatusAsync"));
    }

    /// <summary>
    /// Tests that disposing one of a driver's modules says nothing of the driver.
    /// </summary>
    /// <param name="disposal">The statements that dispose the module.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await driver.Custom.DisposeAsync();")]
    [InlineData("CustomModule module = driver.Custom; await module.DisposeAsync();")]
    public async Task CommandAfterDisposalOfAModule_IsStillReported(string disposal)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod()
                {
                    CustomDriver driver = new CustomDriver();
                    {{disposal}}
                    await {|#0:driver.Session.StatusAsync()|};
                }
            }

            public class CustomDriver : BiDiDriver
            {
                public CustomModule Custom => new(this);
            }

            public class CustomModule : Module, IAsyncDisposable
            {
                public CustomModule(IBiDiModuleHost driver) : base(driver) { }

                public override string ModuleName => "custom";

                public ValueTask DisposeAsync() => default;
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StatusAsync"));
    }

    /// <summary>
    /// Tests that the driver a <c>using</c> statement's body gives the variable is not taken for the one it disposes.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DriverGivenToTheVariableInsideAUsing_IsStillJudged()
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(
            CreateDisposalSource($"{CreateDriver} await using (driver) {{ driver = new BiDiDriver(); }} await {{|#0:driver.Session.StatusAsync()|}};"),
            new DiagnosticResult(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("StatusAsync"));
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(
            CreateDisposalSource($"{CreateDriver} await using ((driver) = new BiDiDriver()) {{ }} await driver.Session.StatusAsync();"));
    }

    private static async Task VerifyRulesOnStartingAsync(string body)
    {
        string code = CreateDisposalSource(body);
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer>(code);
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver002_EventRegistrationAfterStartAnalyzer>(code);
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer>(code);
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(code);
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(code);
    }

    private static string CreateDisposalSource(string body)
    {
        return $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(IAsyncDisposable source, string text)
                {
                    {{body}}
                }

                private static void Other() { }

                private static IAsyncDisposable CreateUnrelated() => new BiDiDriver();
            }

            public class CustomModule : Module
            {
                public CustomModule(IBiDiModuleHost driver) : base(driver) { }

                public override string ModuleName => "custom";
            }
            """;
    }
}
