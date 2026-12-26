// <copyright file="ResolveRealmCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json.Serialization;

/// <summary>
/// Result for resolving a script realm using the goog:cdp.resolveRealm command.
/// </summary>
public record ResolveRealmCommandResult : CommandResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ResolveRealmCommandResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal ResolveRealmCommandResult()
    {
    }

    /// <summary>
    /// Gets the ID of the CDP execution context that corresponds to the realm.
    /// </summary>
    [JsonPropertyName("executionContextId")]
    [JsonRequired]
    [JsonInclude]
    public long ExecutionContextId { get; internal set; }
}
