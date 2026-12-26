// <copyright file="ChromiumJsonSerializerContext.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium;

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using WebDriverBiDi.Chromium.BrowsingContext;
using WebDriverBiDi.Chromium.Cdp;

/// <summary>
/// The JSON metadata of the types of this package. Each of its modules registers it with the driver, so that the
/// types can be serialized without reflection.
/// </summary>
// ── BrowsingContext ──
[JsonSerializable(typeof(AccessibilityNode))]
[JsonSerializable(typeof(GetAccessibilityTreeCommandParameters))]
[JsonSerializable(typeof(GetAccessibilityTreeCommandResult))]

// ── Cdp ──
[JsonSerializable(typeof(CdpEventReceivedEventArgs))]
[JsonSerializable(typeof(GetSessionCommandParameters))]
[JsonSerializable(typeof(GetSessionCommandResult))]
[JsonSerializable(typeof(ResolveRealmCommandParameters))]
[JsonSerializable(typeof(ResolveRealmCommandResult))]
[JsonSerializable(typeof(SendCommandCommandParameters))]
[JsonSerializable(typeof(SendCommandCommandResult))]
[ExcludeFromCodeCoverage]
internal sealed partial class ChromiumJsonSerializerContext : JsonSerializerContext
{
}
