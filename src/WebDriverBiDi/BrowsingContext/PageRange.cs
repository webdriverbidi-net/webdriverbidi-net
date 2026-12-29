// <copyright file="PageRange.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.BrowsingContext;

using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Represents a page range for printing pages.
/// </summary>
[JsonConverter(typeof(PageRangeJsonConverter))]
public readonly struct PageRange
{
    private readonly string? stringValue;
    private readonly ulong numericValue;
    private readonly bool isString;

    private PageRange(string value)
    {
        this.stringValue = value;
        this.isString = true;
    }

    private PageRange(ulong value)
    {
        this.numericValue = value;
        this.isString = false;
    }

    /// <summary>
    /// Operator converting a string to a PageRange.
    /// </summary>
    /// <param name="value">The string value of the page range.</param>
    public static implicit operator PageRange(string value) => new(value);

    /// <summary>
    /// Operator converting an unsigned long to a PageRange.
    /// </summary>
    /// <param name="value">The unsigned long value of the page range.</param>
    public static implicit operator PageRange(ulong value) => new(value);

    /// <summary>
    /// Writes the range as a JSON string or number, according to the type of value it was created from.
    /// </summary>
    /// <param name="writer">The writer to which to write the range.</param>
    internal void WriteTo(Utf8JsonWriter writer)
    {
        if (this.isString)
        {
            writer.WriteStringValue(this.stringValue);
        }
        else
        {
            writer.WriteNumberValue(this.numericValue);
        }
    }
}
