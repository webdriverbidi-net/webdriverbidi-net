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
/// </summary>
public class StateTrackingPathTests
{
    /// <summary>
    /// Gets the statements in which every path to the use has made the change.
    /// </summary>
    public static TheoryData<string> CertainStatements =>
    [
        "CHANGE; USE;",
        "CHANGE; if (flag) { USE; }",
        "CHANGE; if (flag) { } else { USE; }",
        "if (flag) { CHANGE; } else { CHANGE; } USE;",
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
    ];

    /// <summary>
    /// Gets the statements in which some path to the use has not made the change.
    /// </summary>
    public static TheoryData<string> UncertainStatements =>
    [
        "if (flag) { CHANGE; } USE;",
        "if (flag) { } else { CHANGE; } USE;",
        "if (flag) { CHANGE; return; } USE;",
        "if (flag) { CHANGE; } else { USE; }",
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
        "bool done = CALL.IsCompleted switch { _ => flag }; USE;",
        "bool done = kind switch { 0 => CALL.IsCompleted, _ => CALL.IsCompleted }; USE;",
        "if (CALL.IsCompleted) { } USE;",
        "switch (CALL.IsCompleted) { default: break; } USE;",
        "while (CALL.IsCompleted) { } USE;",
        "do { } while (CALL.IsCompleted); USE;",
        "for (int i = CALL.GetHashCode(); i < kind; i++) { } USE;",
        "foreach (char c in CALL.ToString()) { } USE;",
    ];

    /// <summary>
    /// Gets the statements with the change inside an expression in which some path to the use has not made the change.
    /// </summary>
    public static TheoryData<string> UncertainExpressions =>
    [
        "bool done = flag ? CALL.IsCompleted : false; USE;",
        "bool done = flag ? false : CALL.IsCompleted; USE;",
        "bool done = flag && CALL.IsCompleted; USE;",
        "bool done = flag || CALL.IsCompleted; USE;",
        "object result = text ?? (object)CALL; USE;",
        "object result = text; result ??= CALL; USE;",
        "bool done = kind switch { 0 => CALL.IsCompleted, _ => false }; USE;",
        "bool done = kind switch { 0 => false, _ => CALL.IsCompleted }; USE;",
        "for (int i = 0; i < kind; i += CALL.GetHashCode()) { } USE;",
    ];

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
    /// Tests a change or a use inside an expression, where every path to the use has made the change. The rules that track
    /// an observer have no such cases, since the calls that start and stop a capture session return nothing.
    /// </summary>
    /// <param name="body">The body of the member under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(CertainExpressions))]
    public async Task ExpressionAfterTheChangeOnEveryPath_IsReportedByEveryDriverRule(string body)
    {
        await VerifyDriverRulesAsync(body, true);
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

    private static async Task VerifyDriverRulesAsync(string body, bool isReported)
    {
        const string driver = "BiDiDriver driver = new BiDiDriver();";
        await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>($"{driver} await driver.StartAsync(text);", body, "driver.StopAsync()", "driver.Session.StatusAsync()", true, isReported);
        await VerifyAsync<BiDiDriver024_DuplicateStartAsyncAnalyzer>(driver, body, "driver.StartAsync(text)", "driver.StartAsync(text)", true, isReported);
        await VerifyAsync<BiDiDriver029_DriverUseAfterDisposalAnalyzer>(driver, body, "driver.DisposeAsync()", "driver.StartAsync(text)", true, isReported);
    }

    private static async Task VerifyObserverRulesAsync(string body, bool isReported)
    {
        const string observer = "EventObserver<EntryAddedEventArgs> observer = source.Log.OnEntryAdded.AddObserver(e => { });";
        await VerifyAsync<BiDiDriver020_CaptureSessionNotStartedAnalyzer>($"{observer} observer.StartCapturingTasks();", body, "observer.StopCapturingTasks()", "observer.WaitForCapturedTasksAsync(1, TimeSpan.Zero)", false, isReported);
        await VerifyAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(observer, body, "observer.StartCapturingTasks()", "observer.StartCapturingTasks()", false, isReported);
        await VerifyAsync<BiDiDriver038_ObserverUseAfterDisposalAnalyzer>(observer, body, "observer.Dispose()", "observer.StartCapturingTasks()", false, isReported);
    }

    private static async Task VerifyAsync<TAnalyzer>(string setup, string body, string change, string use, bool isChangeAwaited, bool isReported)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        string markedUse = isReported ? $"{{|#0:{use}|}}" : use;
        bool isUseAwaited = use.Contains("Async(");

        // As a statement of its own a call is awaited where it returns a task; inside an expression it is not.
        string code = body.Replace("CHANGE;", $"{(isChangeAwaited ? "await " : string.Empty)}{change};")
            .Replace("CALL", change)
            .Replace("USE;", $"{(isUseAwaited ? "await " : string.Empty)}{markedUse};")
            .Replace("USE", markedUse);
        RealAssemblyAnalyzerTest<TAnalyzer> test = new()
        {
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
}
