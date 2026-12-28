// <copyright file="GenericEntryAddedEventArgs.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Log;

using System.Text.Json.Serialization;

/// <summary>
/// Object containing event data for the log.entryAdded event when the entry's <see cref="EntryAddedEventArgs.Type"/>
/// is neither <c>console</c> nor <c>javascript</c>. It has only the properties common to all log entries.
/// </summary>
public record GenericEntryAddedEventArgs : EntryAddedEventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GenericEntryAddedEventArgs" /> class.
    /// </summary>
    [JsonConstructor]
    public GenericEntryAddedEventArgs()
        : base()
    {
    }
}
