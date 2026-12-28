// <copyright file="EntryAddedEventArgs.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Log;

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using WebDriverBiDi.Internal;
using WebDriverBiDi.JsonConverters;
using WebDriverBiDi.Script;

/// <summary>
/// Object containing event data for the log.entryAdded event. The event data is a
/// <see cref="ConsoleEntryAddedEventArgs"/> for a call to a console method, a
/// <see cref="JavaScriptEntryAddedEventArgs"/> for an uncaught JavaScript error, and a
/// <see cref="GenericEntryAddedEventArgs"/> for an entry of any other type.
/// </summary>
[JsonConverter(typeof(DiscriminatedUnionJsonConverter<EntryAddedEventArgs>))]
[DiscriminatedTypeProperty("type", UnmatchedValueType = typeof(GenericEntryAddedEventArgs))]
[DiscriminatedDerivedType(typeof(ConsoleEntryAddedEventArgs), "console")]
[DiscriminatedDerivedType(typeof(JavaScriptEntryAddedEventArgs), "javascript")]
public abstract record EntryAddedEventArgs : WebDriverBiDiEventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EntryAddedEventArgs" /> class.
    /// </summary>
    internal EntryAddedEventArgs()
        : base()
    {
    }

    /// <summary>
    /// Gets the type of log entry. The type determines the type of this object: <c>console</c> for
    /// <see cref="ConsoleEntryAddedEventArgs"/>, <c>javascript</c> for
    /// <see cref="JavaScriptEntryAddedEventArgs"/>, and any other value for
    /// <see cref="GenericEntryAddedEventArgs"/>.
    /// </summary>
    [JsonPropertyName("type")]
    [JsonRequired]
    [JsonInclude]
    public string Type { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the log level of the log entry.
    /// </summary>
    [JsonPropertyName("level")]
    [JsonRequired]
    [JsonInclude]
    public LogLevel Level { get; internal set; } = LogLevel.Error;

    /// <summary>
    /// Gets the source of the log entry.
    /// </summary>
    [JsonPropertyName("source")]
    [JsonRequired]
    [JsonInclude]
    public Source Source { get; internal set; } = new();

    /// <summary>
    /// Gets the text of the log entry.
    /// </summary>
    [JsonPropertyName("text")]
    [JsonRequired]
    [JsonInclude]
    public string? Text { get; internal set; }

    /// <summary>
    /// Gets the stack trace of the log entry.
    /// </summary>
    [JsonPropertyName("stackTrace")]
    [JsonInclude]
    public StackTrace? StackTrace { get; internal set; }

    /// <summary>
    /// Gets the timestamp in UTC of the log entry.
    /// </summary>
    [JsonIgnore]
    public DateTime Timestamp { get; internal set; } = DateTimeUtilities.UnixEpoch;

    /// <summary>
    /// Gets the timestamp as the total number of milliseconds elapsed since the start of the Unix epoch (1 January 1970 12:00AM UTC).
    /// </summary>
    [JsonPropertyName("timestamp")]
    [JsonRequired]
    [JsonInclude]
    public ulong EpochTimestamp
    {
        get;
        internal set
        {
            field = value;
            this.Timestamp = DateTimeUtilities.FromUnixEpochMilliseconds(value);
        }
    }

    /// <summary>
    /// Casts this <see cref="EntryAddedEventArgs"/> to a type-specific entry added event args, throwing
    /// if it is not of that type. Use <see cref="TryAs{T}"/> to test without throwing.
    /// </summary>
    /// <typeparam name="T">The specific type of EntryAddedEventArgs to return.</typeparam>
    /// <returns>This instance cast to the specified type.</returns>
    /// <exception cref="WebDriverBiDiException">Thrown if this EntryAddedEventArgs is not the specified type.</exception>
    public T As<T>()
        where T : EntryAddedEventArgs
    {
        if (this is T castValue)
        {
            return castValue;
        }

        throw new WebDriverBiDiException($"EntryAddedEventArgs of type '{this.Type}' cannot be cast to type '{typeof(T).Name}'");
    }

    /// <summary>
    /// Attempts to cast this <see cref="EntryAddedEventArgs"/> to a type-specific entry added event
    /// args, returning <see langword="false"/> rather than throwing when it is not of that type.
    /// </summary>
    /// <typeparam name="T">The specific type of EntryAddedEventArgs to return.</typeparam>
    /// <param name="result">When this method returns, contains the cast value or null if the cast failed.</param>
    /// <returns><see langword="true"/> if the cast was successful; otherwise, <see langword="false"/>.</returns>
    public bool TryAs<T>([NotNullWhen(true)] out T? result)
        where T : EntryAddedEventArgs
    {
        if (this is T converted)
        {
            result = converted;
            return true;
        }

        result = null;
        return false;
    }
}
