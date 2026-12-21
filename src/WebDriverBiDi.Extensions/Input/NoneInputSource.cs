// <copyright file="NoneInputSource.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

using WebDriverBiDi.Script;

/// <summary>
/// An input source that performs actions that do not apply to input devices. Examples include
/// pauses, which set how long a tick lasts without any device acting; and scrolling an element
/// into the view port during the execution of an action sequence.
/// </summary>
public class NoneInputSource : InputSource
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NoneInputSource"/> class.
    /// </summary>
    /// <param name="sourceId">The ID of the input source.</param>
    internal NoneInputSource(string sourceId)
        : base(sourceId)
    {
    }

    /// <summary>
    /// Gets the kind of device, <see cref="InputSourceKind.None"/>.
    /// </summary>
    public override InputSourceKind DeviceKind => InputSourceKind.None;

    /// <summary>
    /// Creates an action to scroll an element into view during an action sequence.
    /// </summary>
    /// <param name="element">The <see cref="SharedReference"/> representing the element to scroll into view.</param>
    /// <param name="onlyIfNecessary"><see langword="true"/> to scroll into view only if needed; otherwise, <see langword="false"/>. Defaults to <see langword="null"/>, which implies scrolling only when needed.</param>
    /// <param name="block">The <see cref="ScrollIntoViewAlignment"/> value describing where to scroll the element relative to its container on the block axis, the direction in which lines of text stack (vertical for horizontal text). Defaults to <see langword="null"/>, which implies scrolling to the end of the container (the bottom for horizontal text).</param>
    /// <param name="inline">The <see cref="ScrollIntoViewAlignment"/> value describing where to scroll the element relative to its container on the inline axis, the direction in which text runs within a line (horizontal for horizontal text). Defaults to <see langword="null"/>, which implies scrolling to the nearest point of the container.</param>
    /// <returns>The <see cref="InputAction"/> representing the action.</returns>
    public InputAction CreateScrollIntoView(SharedReference element, bool? onlyIfNecessary = null, ScrollIntoViewAlignment? block = null, ScrollIntoViewAlignment? inline = null)
    {
        ScrollIntoViewAction action = new(new ElementOrigin(element))
        {
            OnlyIfNecessary = onlyIfNecessary,
            Block = block,
            Inline = inline,
        };
        return new InputAction(this.SourceId, action);
    }
}
