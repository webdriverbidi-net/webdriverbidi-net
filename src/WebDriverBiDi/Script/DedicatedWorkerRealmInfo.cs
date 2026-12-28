// <copyright file="DedicatedWorkerRealmInfo.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Script;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Object representing a dedicated worker realm for executing script.
/// </summary>
public record DedicatedWorkerRealmInfo : RealmInfo
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DedicatedWorkerRealmInfo"/> class.
    /// </summary>
    [JsonConstructor]
    internal DedicatedWorkerRealmInfo()
        : base()
    {
    }

    /// <summary>
    /// Gets the read-only list of IDs of realms that are owners of this realm.
    /// </summary>
    [JsonIgnore]
    public IList<string> OwnerIds => this.SerializableOwnerIds.AsReadOnly();

    /// <summary>
    /// Gets or sets the list of IDs of realms that are owners of this realm for serialization purposes.
    /// </summary>
    [JsonPropertyName("owners")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<string>))]
    internal List<string> SerializableOwnerIds { get; set; } = [];
}
