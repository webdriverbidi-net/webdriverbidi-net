// <copyright file="RealmTarget.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Script;

using System.Text.Json.Serialization;

/// <summary>
/// A script target for a realm.
/// </summary>
public class RealmTarget : Target
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RealmTarget"/> class.
    /// </summary>
    /// <param name="realmId">The ID of the realm.</param>
    public RealmTarget(string realmId)
    {
        this.RealmId = realmId;
    }

    /// <summary>
    /// Gets or sets the ID of the realm.
    /// </summary>
    [JsonPropertyName("realm")]
    public string RealmId { get; set; }
}
