// <copyright file="NetStandardCompatibilityFixture.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Compatibility.Tests;

using WebDriverBiDi.TestUtilities;

public class NetStandardCompatibilityFixture : IAsyncLifetime
{
    // The netstandard2.0 smoke test application only needs a normal framework-dependent build,
    // not a publish, so it is built directly, mirroring AotCompilationEnvironmentFixture's approach
    // for its own sibling app. Its project directory is stamped into this assembly by an
    // AssemblyMetadata item in the project file, so that it does not depend on the shape of this
    // assembly's own output path.
    private static readonly string SmokeAppProjectDir = TestProjectDirectory.Resolve(typeof(NetStandardCompatibilityFixture).Assembly, "NetStandardTestApplicationProjectDirectory");

    // The pipe-peer application is copied next to this test assembly by the project's None items;
    // the smoke application is handed this path so it can launch the peer for the PipeConnection
    // round trip that exercises the netstandard2.0 pipe code paths.
    private static readonly string PipePeerDllPath = Path.Combine(AppContext.BaseDirectory, "TestApplications", "WebDriverBiDi.NamedPipeTestApplication.dll");

    public string BuildDir { get; private set; } = string.Empty;

    public string DllPath { get; private set; } = string.Empty;

    public string PipePeerPath => PipePeerDllPath;

    public string FakeBrowserPath { get; } = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "WebDriverBiDi.FakeBrowser.exe" : "WebDriverBiDi.FakeBrowser");

    public async ValueTask InitializeAsync()
    {
        // Build to a dedicated directory to avoid conflicts with regular builds, and so
        // the resulting directory contains this app's full framework-dependent deployment
        // (entry DLL, .deps.json, runtimeconfig.json, and every copy-local dependency,
        // including the netstandard2.0 build of WebDriverBiDi.dll and its polyfill
        // packages) in one place, ready to run directly with `dotnet <dll>`.
        this.BuildDir = Path.Combine(SmokeAppProjectDir, "bin", "NetStandardSmokeTestBuild");

        RunProcessResult buildExit = await ProcessRunner.RunProcessAsync(
            "dotnet",
            $"build \"{SmokeAppProjectDir}\" -c Release -o \"{this.BuildDir}\" -p:TreatWarningsAsErrors=true",
            workingDirectory: SmokeAppProjectDir,
            timeout: TimeSpan.FromMinutes(3),
            diagnosticReporter: (output) => TestContext.Current.SendDiagnosticMessage(output));

        Assert.True(buildExit.ExitCode == 0, buildExit.Describe());

        this.DllPath = Path.Combine(this.BuildDir, "WebDriverBiDi.NetStandardTestApplication.dll");
        Assert.True(File.Exists(this.DllPath));

        // Defense-in-depth: confirm the netstandard2.0 build of the library actually
        // landed in the output. If this ever fails, the SetTargetFramework metadata on
        // the smoke app's ProjectReference to WebDriverBiDi.csproj has stopped working,
        // and the test below would otherwise silently validate the wrong assembly.
        string libraryPath = Path.Combine(this.BuildDir, "WebDriverBiDi.dll");
        Assert.True(File.Exists(libraryPath));

        // The pipe-peer application must have been copied next to this test assembly; the smoke app
        // launches it to exercise the netstandard2.0 PipeConnection round trip.
        Assert.True(File.Exists(PipePeerDllPath), $"Pipe peer application not found at {PipePeerDllPath}.");
        Assert.True(File.Exists(this.FakeBrowserPath), $"Fake browser not found at {this.FakeBrowserPath}.");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
