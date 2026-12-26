// <copyright file="ResolveRealmCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the goog:cdp.resolveRealm command.
/// </summary>
public class ResolveRealmCommandParameters : CommandParameters<ResolveRealmCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ResolveRealmCommandParameters"/> class.
    /// </summary>
    /// <param name="realmId">The ID of the realm to resolve.</param>
    public ResolveRealmCommandParameters(string realmId)
    {
        this.RealmId = realmId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "goog:cdp.resolveRealm";

    /// <summary>
    /// Gets or sets the ID of the realm to resolve.
    /// </summary>
    [JsonPropertyName("realm")]
    public string RealmId { get; set; }
}
