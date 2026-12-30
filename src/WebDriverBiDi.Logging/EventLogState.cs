// <copyright file="EventLogState.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Logging;

using System.Collections;
using System.Globalization;
using System.Text;

/// <summary>
/// The structured state of one log entry: the properties of the event it describes, in order.
/// </summary>
/// <remarks>
/// Logging providers recognize structured state by its being a list of key/value pairs, the form that the logging
/// abstractions themselves use, and some, such as the JSON console formatter, write the properties of no other. They
/// expect the message template last, and may write the result of <see cref="ToString"/> as the message.
/// </remarks>
internal sealed class EventLogState : IReadOnlyList<KeyValuePair<string, object?>>
{
    /// <summary>
    /// The key under which the logging abstractions carry a log entry's message template.
    /// </summary>
    public const string OriginalFormatKey = "{OriginalFormat}";

    /// <summary>
    /// The key of the name of the event.
    /// </summary>
    public const string EventNameKey = "EventName";

    private readonly List<KeyValuePair<string, object?>> properties = [];

    /// <summary>
    /// Gets the number of properties.
    /// </summary>
    public int Count => this.properties.Count;

    /// <summary>
    /// Gets the property at a position.
    /// </summary>
    /// <param name="index">The zero-based position of the property.</param>
    /// <returns>The name and value of the property.</returns>
    public KeyValuePair<string, object?> this[int index] => this.properties[index];

    /// <summary>
    /// Sets a property, replacing the value of one that has the same name, so that no name appears twice.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <param name="value">The value of the property.</param>
    public void Set(string name, object? value)
    {
        KeyValuePair<string, object?> property = new(name, value);
        int index = this.IndexOf(name);
        if (index < 0)
        {
            this.properties.Add(property);
        }
        else
        {
            this.properties[index] = property;
        }
    }

    /// <inheritdoc/>
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => this.properties.GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();

    /// <summary>
    /// Gets the message of the log entry.
    /// </summary>
    /// <returns>The message template rendered with the properties, or a description of the event when it has no template.</returns>
    public override string ToString()
    {
        if (this.TryGetValue(OriginalFormatKey, out object? templateObj) && templateObj is string template)
        {
            return this.RenderMessageTemplate(template);
        }

        // An event without a template, such as a self-describing event written with EventSource.Write, is
        // described by its name and payload instead.
        if (this.TryGetValue(EventNameKey, out object? eventNameObj) && eventNameObj is string eventName)
        {
            // Build a simple message from the event name and key payload properties
            List<string> parts = [eventName];

            // Add key properties (skip metadata properties)
            foreach (KeyValuePair<string, object?> property in this.properties)
            {
                if (property.Key is "EventId" or EventNameKey or "EventSource")
                {
                    continue;
                }

                if (property.Value != null)
                {
                    parts.Add($"{property.Key}={FormatTemplateValue(property.Value)}");
                }
            }

            return string.Join(", ", parts);
        }

        return "WebDriverBiDi event";
    }

    /// <summary>
    /// Formats a value substituted into a rendered message, independently of the current culture.
    /// </summary>
    /// <param name="value">The value to format.</param>
    /// <returns>The formatted value.</returns>
    private static string? FormatTemplateValue(object? value)
    {
        return value switch
        {
            null => "(null)",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };
    }

    /// <summary>
    /// Renders a message template with named holes from the values in this state.
    /// </summary>
    /// <param name="template">The message template, whose holes name entries in this state.</param>
    /// <returns>The rendered message.</returns>
    /// <remarks>
    /// The template is scanned once, so a value that itself contains braces is copied as it is rather than
    /// being read as a hole. A hole that names no state entry, and an unterminated brace, are copied literally.
    /// </remarks>
    private string RenderMessageTemplate(string template)
    {
        StringBuilder message = new(template.Length);
        int position = 0;
        while (position < template.Length)
        {
            int holeStart = template.IndexOf('{', position);
            int holeEnd = holeStart < 0 ? -1 : template.IndexOf('}', holeStart + 1);
            if (holeEnd < 0)
            {
                break;
            }

            message.Append(template, position, holeStart - position);
            string holeName = template.Substring(holeStart + 1, holeEnd - holeStart - 1);
            if (this.TryGetValue(holeName, out object? value))
            {
                message.Append(FormatTemplateValue(value));
            }
            else
            {
                message.Append(template, holeStart, holeEnd - holeStart + 1);
            }

            position = holeEnd + 1;
        }

        message.Append(template, position, template.Length - position);
        return message.ToString();
    }

    private bool TryGetValue(string name, out object? value)
    {
        int index = this.IndexOf(name);
        value = index < 0 ? null : this.properties[index].Value;
        return index >= 0;
    }

    private int IndexOf(string name)
    {
        return this.properties.FindIndex(property => property.Key == name);
    }
}
