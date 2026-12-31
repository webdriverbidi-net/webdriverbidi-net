# WebDriverBiDi.NET Performance Benchmarks

This project contains performance benchmarks for the WebDriverBiDi.NET library using BenchmarkDotNet.

**📊 See [REPORTING.md](REPORTING.md) for a quick reference on running and reporting benchmarks.**

## Running Benchmarks

### Run all benchmarks
```bash
dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter '*'
```

### Run specific benchmark class
```bash
dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter "*SerializationBenchmarks*"
```

### Run specific benchmark method
```bash
dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter "*DeserializeCommandResult*"
```

### Export results
```bash
dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter '*' --exporters json markdown
```

## Benchmark Categories

### SerializationBenchmarks
Measures JSON serialization/deserialization performance for protocol messages:
- **SerializeCommandParameters**: Command parameter serialization overhead
- **DeserializeCommandResult**: Result deserialization (a screenshot of one pixel, so a small payload)
- **DeserializeNetworkEvent**: Network event deserialization
- **DeserializeSimpleRemoteValue**: Simple RemoteValue deserialization
- **DeserializeComplexRemoteValue**: Complex discriminated union deserialization

### CommandProcessingBenchmarks
Measures command object creation and initialization overhead:
- **CreateSimpleCommand**: Minimal command with only required fields
- **CreateComplexCommand**: Command with all optional fields populated
- **CreateNetworkInterceptCommand**: Network intercept setup overhead
- **CreateScriptEvaluateCommand**: Script evaluation command creation
- **CreateScriptCallFunctionCommand**: Function call with arguments

### PendingCommandCollectionBenchmarks
Measures the transport's pending-command bookkeeping overhead:
- **AddRemovePendingCommand**: Full add-then-remove round trip through the
  pending-command collection, covering the semaphore acquire/release and the
  backing ConcurrentDictionary insertion and removal. Every command the
  driver sends traverses this path once.

### EventDispatchBenchmarks
Measures dispatch cost for `ObservableEventSource<T>.NotifyObserversAsync` across
multiple observer counts:
- **NotifyObservers (ObserverCount=1, 4, 16)**: Fires one event with the
  specified number of registered no-op observers. The single-observer case
  is the typical production scenario; 4 and 16 reveal the scaling behavior
  of the per-observer dispatch loop. (Reading the observer snapshot takes no
  lock: the array is replaced whole on every change and read once.)
- **NotifyAsyncObservers**: Fires one event to an observer registered with
  `ObservableEventHandlerOptions.RunHandlerAsynchronously`, measuring the
  cost of the asynchronous dispatch path relative to the synchronous one.

### CommandExecutionBenchmarks
Measures the end-to-end cost of `BiDiDriver.ExecuteCommandAsync` against an
in-memory echo connection with zero simulated latency:
- **ExecuteCommandRoundTrip**: Full command round trip — JSON serialization,
  pending-command bookkeeping, send, response synthesis, incoming-message
  queue write/read, response deserialization, and TaskCompletionSource
  completion. The echo connection has no real I/O, but its send path parses
  each command and builds the response, so that constant cost is included;
  compare against a baseline rather than reading it as library overhead alone.
- **ExecuteCommandRoundTripWithCancellationToken**: The same round trip made
  with a real `CancellationToken`, which is the shape BIDI004 and BIDI013 ask
  callers to write. Passing a token makes `Command.WaitForCompletionAsync`
  register a callback on the token rather than none. The driver builds one
  linked `CancellationTokenSource` for every command, with or without a token;
  the ones for waiting on another send or on the connection lock are not needed
  in the uncontended round trip measured here. The difference between the
  two methods is the price of passing a token through the round trip.

The echo connection synthesizes its response in `SendConnectionDataAsync`, the
seam a real connection writes bytes at, so both methods pay for the base class's
send orchestration — the `IsActive` checks, the trace-guarded log call, and the
send semaphore — exactly as a real send does.

## Understanding Results

BenchmarkDotNet provides:
- **Mean**: Average execution time
- **Error**: Half of 99.9% confidence interval
- **StdDev**: Standard deviation of all measurements
- **Gen0/Gen1/Gen2**: Garbage collections per 1000 operations
- **Allocated**: Allocated memory per operation

## Performance Goals

For a protocol library, key metrics to optimize:
1. **Deserialization**: < 50μs for typical events/results
2. **Serialization**: < 20μs for typical commands
3. **Allocations**: Minimize per-operation allocations
4. **GC pressure**: Low Gen0, zero Gen1/Gen2 in hot paths

## Reporting Results

### For GitHub Issues/PRs (Markdown Table)
Use the default console output or markdown exporter for easy copy-paste:
```bash
dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter '*'

# Or export as markdown file
dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter '*' --exporters markdown
# Results in: BenchmarkDotNet.Artifacts/results/*-report-github.md
```

Copy the summary table from console output or the generated markdown file. Example:
```markdown
| Method                        | Mean      | Error    | Allocated |
|------------------------------ |----------:|---------:|----------:|
| SerializeCommandParameters    | 1.234 μs  | 0.045 μs |     512 B |
| DeserializeCommandResult      | 2.567 μs  | 0.089 μs |    1024 B |
```

### For Historical Tracking (JSON)
Export to JSON for programmatic comparison and historical analysis:
```bash
dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter '*' --exporters json

# Results in: BenchmarkDotNet.Artifacts/results/*-report-full-compressed.json
```

Store these files under the names the comparison script looks for. `compare-benchmarks.sh` resolves a
baseline per benchmark class as `ci-baseline-<ClassName>.json`, so any other filename is ignored:
```bash
# After running benchmarks for a release
cp BenchmarkDotNet.Artifacts/results/*-report-full-compressed.json \
   test/WebDriverBiDi.Benchmarks/baselines/
# then rename each to ci-baseline-<ClassName>.json
```

### For Detailed Analysis (HTML + CSV)
Generate comprehensive reports for deep-dive analysis:
```bash
dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter '*' --exporters html csv

# HTML report: BenchmarkDotNet.Artifacts/results/*-report.html (open in browser)
# CSV data: BenchmarkDotNet.Artifacts/results/*-report.csv (for Excel/Google Sheets)
```

### Comparing Baseline vs. Current
To compare against a previous run:

1. **Save baseline** (e.g., before a refactor):
   ```bash
   dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter '*'
   cp -r BenchmarkDotNet.Artifacts/results BenchmarkDotNet.Artifacts/baseline-results
   ```

2. **Make changes** to code

3. **Run benchmarks again** and compare:
   ```bash
   dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter '*'
   ```

4. **Manual comparison**: Compare the Mean/Allocated columns in console output

5. **Automated comparison** (the same script CI uses):
   ```bash
   # Compare a fresh JSON run against the committed baselines
   scripts/compare-benchmarks.sh BenchmarkDotNet.Artifacts/results test/WebDriverBiDi.Benchmarks/baselines
   ```

## What to Look For

When reviewing benchmark results, focus on:

1. **Regression thresholds** (these match `scripts/compare-benchmarks.sh` and the CI comment legend):
   - 🟢 <25% slower (mean time): Normal variance
   - 🟡 +25% mean time or +10% allocations: Investigate if critical path
   - 🔴 +50% mean time or +25% allocations: Likely regression, needs attention

2. **Memory allocations**:
   - 🟢 No increase or reduction: Good
   - 🟡 Small increase (<1KB): Usually acceptable
   - 🔴 Significant increase (>1KB) or Gen1/Gen2 collections: Needs investigation

3. **Critical hot paths** (prioritize these):
   - `DeserializeNetworkEvent` - runs for every network event
   - `DeserializeCommandResult` - runs for every command response
   - `DeserializeComplexRemoteValue` - common in script evaluation

## Pre-Release Checklist

Before tagging a release:

1. Run full benchmark suite:
   ```bash
   dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter '*' --exporters json markdown
   ```

2. Compare against last release baseline (if available):
   ```bash
   # Compare markdown summaries or JSON files
   ```

3. Document any significant changes (>20%) in release notes

4. Refresh the committed baselines: run the **Benchmark Baseline** workflow
   (`.github/workflows/benchmark-baseline.yml`), download the `benchmark-baseline` artifact, and drop its
   `ci-baseline-<ClassName>.json` files into `test/WebDriverBiDi.Benchmarks/baselines/`. Baselines are
   produced on a CI runner so they match the hardware the comparison runs on.

5. Commit the refreshed baselines so future PRs compare against a stable reference point.

## Tips for Accurate Results

- **Run in Release mode**: Always use `-c Release`
- **Close other applications**: Minimize background noise
- **Multiple runs**: Run 2-3 times if results seem unusual
- **Consistent hardware**: Use same machine for comparisons
- **Warm system**: Let first run complete before trusting results (BenchmarkDotNet handles warmup, but cold system state matters)
- **Check for warnings**: BenchmarkDotNet will warn about issues like short iteration times
