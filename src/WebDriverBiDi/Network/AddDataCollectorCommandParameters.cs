// <copyright file="AddDataCollectorCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the network.addDataCollector command.
/// </summary>
public class AddDataCollectorCommandParameters : CommandParameters<AddDataCollectorCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AddDataCollectorCommandParameters"/> class.
    /// </summary>
    /// <param name="maxEncodedDataSize">
    /// The maximum size (in bytes) allocated to be collected for each request or response collected.
    /// Note carefully that zero (0) is an invalid value for maximum size.
    /// </param>
    /// <param name="dataType">The <see cref="DataType"/> for which data will be collected.</param>
    /// <param name="additionalDataTypes">The additional <see cref="DataType"/>s for which data will be collected.</param>
    public AddDataCollectorCommandParameters(ulong maxEncodedDataSize, DataType dataType, params DataType[] additionalDataTypes)
    {
        this.MaxEncodedDataSize = maxEncodedDataSize;
        this.DataTypes.Add(dataType);
        this.DataTypes.UnionWith(additionalDataTypes);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AddDataCollectorCommandParameters"/> class.
    /// </summary>
    /// <param name="maxEncodedDataSize">
    /// The maximum size (in bytes) allocated to be collected for each request or response collected.
    /// Note carefully that zero (0) is an invalid value for maximum size.
    /// </param>
    /// <param name="dataTypes">The <see cref="DataType"/>s for which data will be collected.</param>
    public AddDataCollectorCommandParameters(ulong maxEncodedDataSize, IEnumerable<DataType> dataTypes)
    {
        this.MaxEncodedDataSize = maxEncodedDataSize;
        this.DataTypes.UnionWith(dataTypes);
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "network.addDataCollector";

    /// <summary>
    /// Gets the set of <see cref="DataType"/> values associated with this data collector.
    /// </summary>
    [JsonPropertyName("dataTypes")]
    public HashSet<DataType> DataTypes { get; } = [];

    /// <summary>
    /// Gets or sets the maximum encoded data size for this collector in bytes.
    /// </summary>
    [JsonPropertyName("maxEncodedDataSize")]
    public ulong MaxEncodedDataSize { get; set; }

    /// <summary>
    /// Gets or sets the type of this data collector. If unset, defaults to <see cref="CollectorType.Blob"/>.
    /// </summary>
    [JsonPropertyName("collectorType")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CollectorType? CollectorType { get; set; }

    /// <summary>
    /// Gets the list of browsing context IDs for which to collect network data.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The protocol requires this property, when present, to contain at least one entry.
    /// An empty list therefore means "not specified": the property is omitted from the JSON
    /// payload entirely, and an empty array is never sent. Add entries to the list to scope
    /// the command.
    /// </para>
    /// <para>
    /// Each ID must be that of a top-level browsing context. The remote end rejects any other with an
    /// <c>invalid argument</c> error.
    /// </para>
    /// <para>
    /// The two scopes are mutually exclusive: a command that names both browsing contexts and user contexts is
    /// rejected by the remote end with an <c>invalid argument</c> error. Scope the command one way or the other.
    /// </para>
    /// </remarks>
    [JsonIgnore]
    public List<string> BrowsingContextIds { get; } = [];

    /// <summary>
    /// Gets the list of user context IDs for which to collect network data.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The protocol requires this property, when present, to contain at least one entry.
    /// An empty list therefore means "not specified": the property is omitted from the JSON
    /// payload entirely, and an empty array is never sent. Add entries to the list to scope
    /// the command.
    /// </para>
    /// <para>
    /// The two scopes are mutually exclusive: a command that names both browsing contexts and user contexts is
    /// rejected by the remote end with an <c>invalid argument</c> error. Scope the command one way or the other.
    /// </para>
    /// </remarks>
    [JsonIgnore]
    public List<string> UserContextIds { get; } = [];

    /// <summary>
    /// Gets the list of browsing context IDs for which to collect network data for serialization purposes.
    /// </summary>
    [JsonPropertyName("contexts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal List<string>? SerializableBrowsingContextIds
    {
        get
        {
            if (this.BrowsingContextIds.Count == 0)
            {
                return null;
            }

            return this.BrowsingContextIds;
        }
    }

    /// <summary>
    /// Gets the list of user context IDs for which to collect network data for serialization purposes.
    /// </summary>
    [JsonPropertyName("userContexts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal List<string>? SerializableUserContextIds
    {
        get
        {
            if (this.UserContextIds.Count == 0)
            {
                return null;
            }

            return this.UserContextIds;
        }
    }
}
