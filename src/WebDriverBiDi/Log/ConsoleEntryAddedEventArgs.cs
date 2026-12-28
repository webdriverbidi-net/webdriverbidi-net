// <copyright file="ConsoleEntryAddedEventArgs.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Log;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;
using WebDriverBiDi.Script;

/// <summary>
/// Object containing event data for the log.entryAdded event when the entry comes from a call to a console method,
/// such as <c>console.log()</c>.
/// </summary>
public record ConsoleEntryAddedEventArgs : EntryAddedEventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConsoleEntryAddedEventArgs" /> class.
    /// </summary>
    [JsonConstructor]
    public ConsoleEntryAddedEventArgs()
        : base()
    {
        this.Type = "console";
    }

    /// <summary>
    /// Gets the name of the console method that was called.
    /// </summary>
    [JsonPropertyName("method")]
    [JsonRequired]
    [JsonInclude]
    public string Method { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the read-only list of arguments passed to the console method.
    /// </summary>
    [JsonIgnore]
    public IList<RemoteValue> Arguments => this.SerializableArguments.AsReadOnly();

    /// <summary>
    /// Gets or sets the arguments passed to the console method for serialization purposes.
    /// </summary>
    [JsonPropertyName("args")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<RemoteValue>))]
    internal List<RemoteValue> SerializableArguments { get; set; } = [];
}
