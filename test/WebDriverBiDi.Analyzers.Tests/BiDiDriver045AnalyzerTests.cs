// <copyright file="BiDiDriver045AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver045 analyzer.
/// </summary>
public class BiDiDriver045AnalyzerTests
{
    /// <summary>
    /// Tests that a mutation of a captured collection is reported in a handler whose invocations can overlap.
    /// </summary>
    /// <param name="statements">The statements, with the mutation marked.</param>
    /// <param name="collectionName">The name of the collection.</param>
    /// <param name="collectionType">The collection's type, as the diagnostic displays it.</param>
    /// <param name="operation">The operation, as the diagnostic names it.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => {|#0:list.Add(\"x\")|}, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(delegate(EntryAddedEventArgs e) { {|#0:shared.Remove(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "shared", "List<string>", "Remove()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => {|#0:counts[\"k\"]|} = 1, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "counts", "Dictionary<string, int>", "the indexer")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => {|#0:counts[\"k\"]|} += 1, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "counts", "Dictionary<string, int>", "the indexer")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => {|#0:counts[\"k\"]|}++, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "counts", "Dictionary<string, int>", "the indexer")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => --{|#0:counts[\"k\"]|}, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "counts", "Dictionary<string, int>", "the indexer")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => {|#0:seen.Add(\"x\")|}, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "seen", "HashSet<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { list.Contains(\"x\"); await Task.Yield(); {|#0:list.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Add()")]
    [InlineData("Action<EntryAddedEventArgs> handler = e => {|#0:list.Add(\"x\")|}; driver.Log.OnEntryAdded.AddObserver(handler, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver((Action<EntryAddedEventArgs>)(e => {|#0:list.Add(\"x\")|}), ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(handlerOptions: ObservableEventHandlerOptions.RunHandlerAsynchronously, handler: e => {|#0:list.Add(\"x\")|});", "list", "List<string>", "Add()")]
    [InlineData("driver.Log?.OnEntryAdded.AddObserver(e => {|#0:list.Add(\"x\")|}, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { make()(); lock (gate) { list.Add(\"y\"); } {|#0:list.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { {|#0:(list).Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { {|#0:list!.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { list?{|#0:.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { {|#0:((ICollection<string>)list).Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { {|#0:linked.AddAfter(linked.First!, \"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "linked", "LinkedList<string>", "AddAfter()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { {|#0:linked.AddBefore(linked.First!, \"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "linked", "LinkedList<string>", "AddBefore()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { {|#0:list.Reverse()|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "list", "List<string>", "Reverse()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { {|#0:sorted.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "sorted", "SortedSet<string>", "Add()")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { ({|#0:counts[\"k\"]|}) = 1; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "counts", "Dictionary<string, int>", "the indexer")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { {|#0:counts![\"k\"]|} = 1; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);", "counts", "Dictionary<string, int>", "the indexer")]
    public async Task CapturedCollectionMutatedInDetachedHandler_ReportsWarning(string statements, string collectionName, string collectionType, string operation)
    {
        DiagnosticResult expected = new DiagnosticResult(BiDiDriver045_SharedCollectionInDetachedHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments(collectionName, collectionType, operation);

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver045_SharedCollectionInDetachedHandlerAnalyzer>(CreateSource(statements), expected);
    }

    /// <summary>
    /// Tests that a mutation that can follow an <c>await</c> on some path is reported, and that waiting for a task does
    /// not count as synchronizing.
    /// </summary>
    /// <param name="statements">The statements, with the mutation marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { if (flag) { await Task.Delay(1); } {|#0:list.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { try { await Task.Delay(1); } finally { {|#0:list.Add(\"x\")|}; } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { try { await Task.Delay(1); return; } finally { {|#0:list.Add(\"x\")|}; } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { try { await Task.Delay(1); } catch (Exception) { {|#0:list.Add(\"x\")|}; } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { try { list.Contains(\"x\"); } catch (Exception) { await Task.Delay(1); } finally { {|#0:list.Add(\"x\")|}; } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { foreach (string s in shared) { await Task.Delay(1); } {|#0:list.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { for (int i = 0; i < 2; i++) { {|#0:list.Add(\"x\")|}; await Task.Delay(1); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { for (int i = 0; i < 2; await Task.Delay(1)) { {|#0:list.Add(\"x\")|}; } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { while (flag) { {|#0:list.Add(\"x\")|}; await Task.Delay(1); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { do { {|#0:list.Add(\"x\")|}; } while (await Task.FromResult(flag)); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { foreach (string s in shared) { {|#0:list.Add(\"x\")|}; if (flag) { await Task.Delay(1); } } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { if (flag) await foreach (string s in stream) { {|#0:list.Add(\"x\")|}; } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { await using (resource) { } {|#0:list.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { { await using IAsyncDisposable held = resource; } {|#0:list.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { bool ready = flag && await Task.FromResult(true); {|#0:list.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { await work.WaitAsync(TimeSpan.FromSeconds(1)); {|#0:list.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { work.Wait(); {|#0:list.Add(\"x\")|}; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => {|#0:list.Add(await Task.FromResult(\"x\"))|}, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("Action<EntryAddedEventArgs> handler = e => {|#0:list.Add(\"x\")|}; driver.Log.OnEntryAdded.AddObserver(handler, ObservableEventHandlerOptions.RunHandlerAsynchronously); driver.Log.OnEntryAdded.AddObserver(handler, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    public async Task MutationThatMayFollowAnAwait_ReportsOneWarning(string statements)
    {
        DiagnosticResult expected = new DiagnosticResult(BiDiDriver045_SharedCollectionInDetachedHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("list", "List<string>", "Add()");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver045_SharedCollectionInDetachedHandlerAnalyzer>(CreateSource(statements), expected);
    }

    /// <summary>
    /// Tests that nothing is reported for a handler that runs one event at a time, a handler that synchronizes, a
    /// collection that is not shared or is thread-safe, and an operation that does not write.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => list.Add(\"x\"));")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => list.Add(\"x\"), ObservableEventHandlerOptions.RunHandlerSynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => list.Add(\"x\"), options);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => list.Add(\"x\"), description: \"log\");")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { list.Add(\"x\"); await Task.Yield(); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { list.Add(\"x\"); return Task.CompletedTask; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(this.Handle, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("Action<EntryAddedEventArgs> handler = e => list.Add(\"x\"); handler = e => { }; driver.Log.OnEntryAdded.AddObserver(handler, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { lock (gate) { list.Add(\"x\"); counts[\"k\"] = 1; } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { Monitor.Enter(gate); list.Add(\"x\"); Monitor.Exit(gate); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => bag.Add(\"x\"), ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { List<string> own = new(); own.Add(\"x\"); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { this.items.Add(\"x\"); items.Add(\"y\"); this.items[0] = \"z\"; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => abstraction.Add(\"x\"), ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { bool found = list.Contains(\"x\"); int count = list.Count; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { IEnumerable<string> reversed = list.Reverse<string>(); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { string first = list[0]; first = list[0]; int negated = -counts[\"k\"]; }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => custom.Add(\"x\"), ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { Action deferred = () => list.Add(\"x\"); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => text.Insert(0, \"x\"), ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("list.Add(\"x\"); counts[\"k\"] = 1;")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { late.Add(\"x\"); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("custom.AddObserver(() => list.Add(\"x\"), ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver({|CS1503:42|}, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => list.Add({|CS1503:42|}), ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { list.Add(\"x\"); if (flag) { await Task.Delay(1); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { list.Add(\"x\"); foreach (string s in shared) { await Task.Delay(1); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { if (flag) { await Task.Delay(1); } else { list.Add(\"x\"); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { if (flag) { await Task.Delay(1); return; } list.Add(\"x\"); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { foreach (string s in shared) { list.Add(\"x\"); if (flag) { await Task.Delay(1); return; } } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { foreach (string s in shared) { list.Add(\"x\"); if (flag) { await Task.Delay(1); break; } } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { for (list.Add(\"x\"); flag; ) { await Task.Delay(1); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { foreach (string s in Same(list.Remove(\"x\"))) { await Task.Delay(1); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { for (Task first = Task.Delay(1); flag; ) { list.Add(\"x\"); } await Task.Delay(1); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { await using IAsyncDisposable held = resource; list.Add(\"x\"); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { await gate2.WaitAsync(); list.Add(\"x\"); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { using (await asyncLock.LockAsync()) { list.Add(\"x\"); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { using (await asyncLock.EnterAsync()) { list.Add(\"x\"); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { IEnumerable<string> reversed = sorted.Reverse(); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { if (readerWriter.TryEnterWriteLock(1)) { list.Add(\"x\"); readerWriter.ExitWriteLock(); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { readerWriter.EnterUpgradeableReadLock(); list.Add(\"x\"); readerWriter.ExitUpgradeableReadLock(); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { if (readerWriter.TryEnterUpgradeableReadLock(1)) { list.Add(\"x\"); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { using (asyncLock.Lock()) { list.Add(\"x\"); } }, ObservableEventHandlerOptions.RunHandlerAsynchronously);")]
    public async Task NoProvableRace_NoDiagnostic(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver045_SharedCollectionInDetachedHandlerAnalyzer>(CreateSource(statements));
    }

    private static string CreateSource(string statements)
    {
        return $$"""
            using System;
            using System.Collections.Concurrent;
            using System.Collections.Generic;
            using System.Linq;
            using System.Text;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly List<string> items = new();

                    public void TestMethod(BiDiDriver driver, List<string> shared, ObservableEventHandlerOptions options, bool flag, Task work, IAsyncDisposable resource, IAsyncEnumerable<string> stream, Custom.IAsyncLock asyncLock)
                    {
                        SemaphoreSlim gate2 = new(1);
                        object gate = new();
                        List<string> list = new();
                        Dictionary<string, int> counts = new();
                        HashSet<string> seen = new();
                        LinkedList<string> linked = new();
                        SortedSet<string> sorted = new();
                        ReaderWriterLockSlim readerWriter = new();
                        ConcurrentBag<string> bag = new();
                        IList<string> abstraction = new List<string>();
                        Custom.List<string> custom = new();
                        StringBuilder text = new();
                        Func<Action> make = () => () => { };
                        dynamic late = list;
                        {{statements}}
                    }

                    private static string[] Same(bool value) => [value.ToString()];

                    private void Handle(EntryAddedEventArgs e)
                    {
                    }
                }
            }

            namespace Custom
            {
                using WebDriverBiDi;

                public interface IAsyncLock
                {
                    IDisposable Lock();

                    Task<IDisposable> LockAsync();

                    Task<IDisposable> EnterAsync();
                }

                public class List<T>
                {
                    public void Add(T item) { }

                    public void AddObserver(Action handler, ObservableEventHandlerOptions handlerOptions) { }
                }
            }
            """;
    }
}
