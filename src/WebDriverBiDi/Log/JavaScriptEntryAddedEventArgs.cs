// <copyright file="JavaScriptEntryAddedEventArgs.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Log;

using System.Text.Json.Serialization;

/// <summary>
/// Object containing event data for the log.entryAdded event when the entry is an uncaught JavaScript error.
/// </summary>
public record JavaScriptEntryAddedEventArgs : EntryAddedEventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="JavaScriptEntryAddedEventArgs" /> class.
    /// </summary>
    [JsonConstructor]
    public JavaScriptEntryAddedEventArgs()
        : base()
    {
        this.Type = "javascript";
    }
}
