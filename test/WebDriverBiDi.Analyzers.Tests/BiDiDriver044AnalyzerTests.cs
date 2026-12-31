// <copyright file="BiDiDriver044AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver044 analyzer.
/// </summary>
public class BiDiDriver044AnalyzerTests
{
    private const string Subscribe = "driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))";

    private const string Observe = "driver.Log.OnEntryAdded.AddObserver(e => { })";

    /// <summary>
    /// Tests that a subscription written before the first local subscription for an event it names is reported.
    /// </summary>
    /// <param name="statements">The statements, with the subscription and the late call marked.</param>
    /// <param name="methodName">The name of the late call.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters([driver.Log.OnEntryAdded.EventName]))|}; {|#1:driver.Log.OnEntryAdded.AddDataCollector()|};", "AddDataCollector")]
    [InlineData("await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log\"))|}; IDisposable subscription = {|#1:driver.Log.OnEntryAdded.ToObservable().Subscribe(new Sink())|};", "Subscribe")]
    [InlineData("await {|#0:driver.ExecuteCommandAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("await {|#0:this.field.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:field.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("await {|#0:Property.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:this.Property.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("Task? pending = driver?{|#0:.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; driver?{|#1:.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("await {|#0:driver!.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:((BiDiDriver)driver).Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("if (flag) { int count = 1; await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; count++; } {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("if (flag) { if (which == 1) { return; } await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; } {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("if (flag) { if (which == 1) { await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; } } {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("try { await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; } catch (Exception) { {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|}; }", "AddObserver")]
    [InlineData("if ({|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}.IsCompleted) { {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|}; }", "AddObserver")]
    [InlineData("object? result = {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}.IsCompleted ? {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|} : null;", "AddObserver")]
    [InlineData("switch ({|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}.IsCompleted) { case true: {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|}; break; }", "AddObserver")]
    [InlineData("object? result = {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}.IsCompleted switch { true => {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|}, _ => null };", "AddObserver")]
    [InlineData("Func<Task> setUp = async () => { await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|}; };", "AddObserver")]
    [InlineData("for (int i = 0; i < which; i++) { await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|}; }", "AddObserver")]
    [InlineData("switch (which) { case 1: await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; break; } {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("driver = other; await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; flag = true; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|}; driver = other;", "AddObserver")]
    [InlineData("other.Log.OnEntryAdded.AddObserver(e => { }); await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("driver.Network.OnBeforeRequestSent.AddObserver(e => { }); await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded!.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:(driver!.Log!.OnEntryAdded).AddObserver(e => { })|};", "AddObserver")]
    [InlineData("await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.ToObservable()!.Subscribe(new Sink())|};", "Subscribe")]
    [InlineData("await {|#0:driver.Session!.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")!)|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("while (which > 1) { if (flag) { await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; continue; } {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|}; }", "AddObserver")]
    [InlineData("while (which > 1) { if (flag) { await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; break; } } {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("LogModule log = driver.Log; await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("LogModule log = other.Log; log.OnEntryAdded.AddObserver(e => { }); await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};", "AddObserver")]
    [InlineData("while (which > 1) { while (flag) { await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; break; } {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|}; }", "AddObserver")]
    public async Task SubscriptionBeforeFirstObserver_ReportsWarning(string statements, string methodName)
    {
        DiagnosticResult expected = new DiagnosticResult(BiDiDriver044_SubscriptionBeforeObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithLocation(1)
            .WithArguments("log.entryAdded", methodName);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver044_SubscriptionBeforeObserverAnalyzer>(CreateSource(statements), expected);
    }

    /// <summary>
    /// Tests that a subscription to a whole module is reported once for each of its events observed afterwards.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ModuleSubscriptionBeforeObserversOfTwoEvents_ReportsEach()
    {
        string statements = """
            await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters("network"))|};
            {|#1:driver.Network.OnBeforeRequestSent.AddObserver(e => { })|};
            {|#2:driver.Network.OnResponseCompleted.AddObserver(e => { })|};
            driver.Network.OnResponseCompleted.AddObserver(e => { });
            """;

        DiagnosticResult first = new DiagnosticResult(BiDiDriver044_SubscriptionBeforeObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithLocation(1)
            .WithArguments("network.beforeRequestSent", "AddObserver");
        DiagnosticResult second = new DiagnosticResult(BiDiDriver044_SubscriptionBeforeObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithLocation(2)
            .WithArguments("network.responseCompleted", "AddObserver");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver044_SubscriptionBeforeObserverAnalyzer>(CreateSource(statements), first, second);
    }

    /// <summary>
    /// Tests that nothing is reported when an observer is already in place, when the two calls cannot both run in
    /// that order, and when the subscription's events or driver cannot be read.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { }); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"));")]
    [InlineData("if (flag) { driver.Log.OnEntryAdded.AddObserver(e => { }); } await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"));")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); other.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Network.OnBeforeRequestSent.AddObserver(e => { });")]
    [InlineData("if (flag) { await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); } else { driver.Log.OnEntryAdded.AddObserver(e => { }); }")]
    [InlineData("object result = flag ? driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")) : driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("switch (which) { case 1: await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); break; default: driver.Log.OnEntryAdded.AddObserver(e => { }); break; }")]
    [InlineData("object result = which switch { 1 => driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")), _ => driver.Log.OnEntryAdded.AddObserver(e => { }) };")]
    [InlineData("if (flag) { await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); return; } driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("if (flag) { await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); throw new InvalidOperationException(); } driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("if (flag) { throw new InvalidOperationException((await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))).ToString()); } driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("if (flag) throw new InvalidOperationException((await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))).ToString()); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("switch (which) { case 1: await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); return; } driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("switch (which) { case 1: await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); throw new InvalidOperationException(); } driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("Func<Task<object?>> setUp = async () => { if (flag) { return await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); } driver.Log.OnEntryAdded.AddObserver(e => { }); return null; };")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); Action later = () => driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("async Task SubscribeLocal() { await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); } driver.Log.OnEntryAdded.AddObserver(e => { }); await SubscribeLocal();")]
    [InlineData("SubscribeCommandParameters parameters = new(\"log.entryAdded\"); await driver.Session.SubscribeAsync(parameters); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(eventName)); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("SessionModule session = driver.Session; await session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await Create().Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); Create().Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); holder.field.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await holder.field.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); var observers = from each in new[] { driver } select each.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver = other; driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); (driver, _) = (other, 1); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); Replace(ref driver); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); Replace(ref driver!); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); ref BiDiDriver alias = ref driver; alias = other; driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.ToString();")]
    [InlineData("LogModule log = driver.Log; log.OnEntryAdded.AddObserver(e => { }); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("var log = driver!.Log; log?.OnEntryAdded.AddObserver(e => { }); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("LogModule log = driver.Log; await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); log = other.Log; log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("LogModule log = driver.Log; driver = other; await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("LogModule log = Create().Log; await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("LogModule log = new(driver); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("LogModule log; log = driver.Log; await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); logField.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); foreach (LogModule log in new[] { driver.Log }) { log.OnEntryAdded.AddObserver(e => { }); }")]
    [InlineData("while (true) { if (flag) { await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); break; } driver.Log.OnEntryAdded.AddObserver(e => { }); flag = true; }")]
    [InlineData("while (true) { switch (which) { case 1: if (flag) { await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); break; } driver.Log.OnEntryAdded.AddObserver(e => { }); break; } }")]
    public async Task OrderNotProvablyWrong_NoDiagnostic(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver044_SubscriptionBeforeObserverAnalyzer>(CreateSource(statements));
    }

    /// <summary>
    /// Tests that a subscription sent from inside the driver's own type, on no receiver, is not judged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscriptionOnNoReceiver_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public class DerivedDriver : BiDiDriver
            {
                public async Task SetUpAsync()
                {
                    await ExecuteCommandAsync(new SubscribeCommandParameters("log.entryAdded"));
                    this.Log.OnEntryAdded.AddObserver(e => { });
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver044_SubscriptionBeforeObserverAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a subscription to the CDP module, or to one of its events, is matched to the module's event.
    /// </summary>
    /// <param name="subscribedName">The subscribed name.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("goog:cdp")]
    [InlineData("goog:cdp.Network.requestWillBeSent")]
    public async Task CdpSubscriptionBeforeObserver_ReportsWarning(string subscribedName)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Chromium.Cdp;
            using WebDriverBiDi.Session;

            public class CdpDriver : BiDiDriver
            {
                public CdpDriver()
                {
                    this.Cdp = new CdpModule(this);
                }

                public CdpModule Cdp { get; }
            }

            public class TestClass
            {
                public async Task TestMethod(CdpDriver driver)
                {
                    await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters("{{subscribedName}}"))|};
                    {|#1:driver.Cdp.OnEventReceived.AddObserver(e => { })|};
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver044_SubscriptionBeforeObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithLocation(1)
            .WithArguments("goog:cdp", "AddObserver");

        await AnalyzerTestHelpers.VerifyAnalyzerWithChromiumPackageAsync<BiDiDriver044_SubscriptionBeforeObserverAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a use of the event before the subscription, in a form that does not show whether an observer is added,
    /// leaves the subscription unreported, and that a use of another driver's event, or of the event's name, does not.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("var added = driver.Log.OnEntryAdded; added.AddObserver(e => { }); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("driver.GetModule<LogModule>(\"log\").OnEntryAdded.AddObserver(e => { }); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("LogModule log; log = driver.Log; log.OnEntryAdded.AddObserver(e => { }); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("BiDiDriver alias = driver; alias.Log.OnEntryAdded.AddObserver(e => { }); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("BiDiDriver alias = driver; driver.Log.OnEntryAdded.AddObserver(e => { }); await alias.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); alias.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("var events = driver.Log.OnEntryAdded.ToObservable(); events.Subscribe(new Sink()); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("Watch(driver.Log.OnEntryAdded); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("other.Log.OnEntryAdded.AddObserver(e => { }); await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};")]
    [InlineData("BiDiDriver mine = new BiDiDriver(); mine.Log.OnEntryAdded.AddObserver(e => { }); await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};")]
    [InlineData("string name = driver.Log.OnEntryAdded.EventName; await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};")]
    [InlineData("Action earlier = () => Watch(driver.Log.OnEntryAdded); await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};")]
    [InlineData("driver.Log.ToString(); await {|#0:driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:driver.Log.OnEntryAdded.AddObserver(e => { })|};")]
    [InlineData("foreach (BiDiDriver each in new[] { driver }) { each.Log.OnEntryAdded.AddObserver(e => { }); } await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("BiDiDriver alias; alias = driver; alias.Log.OnEntryAdded.AddObserver(e => { }); await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    public async Task SubscriptionAfterAnotherUseOfTheEvent_ReportedUnlessAnObserverMayBeAdded(string statements)
    {
        DiagnosticResult[] expected = statements.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver044_SubscriptionBeforeObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithLocation(1).WithArguments("log.entryAdded", "AddObserver")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver044_SubscriptionBeforeObserverAnalyzer>(CreateSource(statements), expected);
    }

    private static string CreateSource(string statements)
    {
        return $$"""
            using System;
            using System.Linq;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public BiDiDriver field = new BiDiDriver();

                    public BiDiDriver Property { get; } = new BiDiDriver();

                    public LogModule logField = new LogModule(new BiDiDriver());

                    public static BiDiDriver Create() => new BiDiDriver();

                    public static void Replace(ref BiDiDriver driver) => driver = Create();

                    public static void Watch(ObservableEvent<EntryAddedEventArgs> observed) => observed.AddObserver(e => { });

                    public async Task TestMethod(BiDiDriver driver, BiDiDriver other, TestClass holder, bool flag, int which, string eventName)
                    {
                        {{statements}}
                    }
                }

                public class Sink : IObserver<EntryAddedEventArgs>
                {
                    public void OnCompleted() { }
                    public void OnError(Exception error) { }
                    public void OnNext(EntryAddedEventArgs value) { }
                }
            }
            """;
    }
}
