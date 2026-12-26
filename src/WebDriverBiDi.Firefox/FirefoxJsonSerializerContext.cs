// <copyright file="FirefoxJsonSerializerContext.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox;

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using WebDriverBiDi.Firefox.Debugging;
using WebDriverBiDi.Firefox.Profiler;
using WebDriverBiDi.Firefox.WebExtension;

/// <summary>
/// The JSON metadata of the types of this package. Each of its modules registers it with the driver, so that the
/// types can be serialized without reflection.
/// </summary>
// ── Debugging ──
[JsonSerializable(typeof(BreakpointLocation))]
[JsonSerializable(typeof(CallFrame))]
[JsonSerializable(typeof(CallFrameLocation))]
[JsonSerializable(typeof(CallFrameScope))]
[JsonSerializable(typeof(GetScriptSourceCommandParameters))]
[JsonSerializable(typeof(GetScriptSourceCommandResult))]
[JsonSerializable(typeof(ListScriptsCommandParameters))]
[JsonSerializable(typeof(ListScriptsCommandResult))]
[JsonSerializable(typeof(PausedEventArgs))]
[JsonSerializable(typeof(RemoveBreakpointCommandParameters))]
[JsonSerializable(typeof(RemoveBreakpointCommandResult))]
[JsonSerializable(typeof(ResumeCommandParameters))]
[JsonSerializable(typeof(ResumeCommandResult))]
[JsonSerializable(typeof(ResumedEventArgs))]
[JsonSerializable(typeof(ScopeVariable))]
[JsonSerializable(typeof(SetBreakpointCommandParameters))]
[JsonSerializable(typeof(SetBreakpointCommandResult))]
[JsonSerializable(typeof(SetDebuggerEnabledCommandParameters))]
[JsonSerializable(typeof(SetDebuggerEnabledCommandResult))]
[JsonSerializable(typeof(StepIntoCommandParameters))]
[JsonSerializable(typeof(StepIntoCommandResult))]
[JsonSerializable(typeof(StepOutCommandParameters))]
[JsonSerializable(typeof(StepOutCommandResult))]
[JsonSerializable(typeof(StepOverCommandParameters))]
[JsonSerializable(typeof(StepOverCommandResult))]

// ── Profiler ──
[JsonSerializable(typeof(IsActiveCommandParameters))]
[JsonSerializable(typeof(IsActiveCommandResult))]
[JsonSerializable(typeof(StartCommandParameters))]
[JsonSerializable(typeof(StartCommandResult))]
[JsonSerializable(typeof(StartOptionsCommandParameters))]
[JsonSerializable(typeof(StartPresetCommandParameters))]
[JsonSerializable(typeof(StopCommandParameters))]
[JsonSerializable(typeof(StopCommandResult))]

// ── WebExtension ──
[JsonSerializable(typeof(ExtensionInfo))]
[JsonSerializable(typeof(ExtensionPolicyInfo))]
[JsonSerializable(typeof(ListExtensionsCommandParameters))]
[JsonSerializable(typeof(ListExtensionsCommandResult))]
[ExcludeFromCodeCoverage]
internal sealed partial class FirefoxJsonSerializerContext : JsonSerializerContext
{
}
