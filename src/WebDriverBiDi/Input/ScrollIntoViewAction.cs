// <copyright file="ScrollIntoViewAction.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

using System.Text.Json.Serialization;

/// <summary>
/// An action to scroll an element into the view port during an action sequence.
/// </summary>
public class ScrollIntoViewAction : INoneSourceAction
{
    private ElementOrigin element;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScrollIntoViewAction"/> class.
    /// </summary>
    /// <param name="element">The <see cref="ElementOrigin"/> representing the element to be scrolled into view.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="element"/> is null.</exception>
    public ScrollIntoViewAction(ElementOrigin element)
    {
        this.element = element ?? throw new ArgumentNullException(nameof(element), "Element origin must not be null");
    }

    /// <summary>
    /// Gets the type of the action.
    /// </summary>
    [JsonPropertyName("type")]
    public string Type { get; } = "scrollIntoView";

    /// <summary>
    /// Gets or sets the <see cref="ElementOrigin"/> representing the element to be scrolled into view.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when the value is set to null.</exception>
    [JsonPropertyName("element")]
    public ElementOrigin Element
    {
        get => this.element;
        set => this.element = value ?? throw new ArgumentNullException(nameof(value), "Element origin must not be null");
    }

    /// <summary>
    /// Gets or sets a value indicating whether to scroll the element into view only if it is needed.
    /// When omitted or <see langword="null"/>, the protocol defaults to <see langword="true"/>.
    /// </summary>
    [JsonPropertyName("onlyIfNecessary")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? OnlyIfNecessary { get; set; }

    /// <summary>
    /// Gets or sets the alignment of the element on the block axis, the direction in which lines of text
    /// stack (vertical for horizontal text), when scrolling it into view.
    /// When omitted or <see langword="null"/>, the protocol defaults to
    /// <see cref="ScrollIntoViewAlignment.End"/>.
    /// </summary>
    [JsonPropertyName("block")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ScrollIntoViewAlignment? Block { get; set; }

    /// <summary>
    /// Gets or sets the alignment of the element on the inline axis, the direction in which text runs
    /// within a line (horizontal for horizontal text), when scrolling it into view.
    /// When omitted or <see langword="null"/>, the protocol defaults to
    /// <see cref="ScrollIntoViewAlignment.Nearest"/>.
    /// </summary>
    [JsonPropertyName("inline")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ScrollIntoViewAlignment? Inline { get; set; }
}
