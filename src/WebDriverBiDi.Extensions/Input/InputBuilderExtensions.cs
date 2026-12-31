// <copyright file="InputBuilderExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

using WebDriverBiDi.Script;

/// <summary>
/// Provides extension methods adding common sequences of actions to an <see cref="InputBuilder"/>.
/// </summary>
public static class InputBuilderExtensions
{
    extension(InputBuilder builder)
    {
        /// <summary>
        /// Adds a click at the center of an element, with the default pointer.
        /// </summary>
        /// <remarks>
        /// The browser does not scroll to the element. If it is not in view, the browser may reject the actions, or perform
        /// them on something else.
        /// </remarks>
        /// <param name="elementReference">The element.</param>
        /// <param name="button">The button to click.</param>
        /// <returns>The builder, for chaining.</returns>
        public InputBuilder AddClickOnElementAction(SharedReference elementReference, PointerButton button = PointerButton.Left)
        {
            PointerInputSource pointer = builder.DefaultPointerInputSource;
            return builder.AddAction(pointer.CreatePointerMove(0, 0, Origin.Element(new ElementOrigin(elementReference))))
                .AddAction(pointer.CreatePointerDown(button))
                .AddAction(pointer.CreatePointerUp(button));
        }

        /// <summary>
        /// Adds a double click at the center of an element, with the default pointer.
        /// </summary>
        /// <remarks>
        /// The browser does not scroll to the element. If it is not in view, the browser may reject the actions, or perform
        /// them on something else.
        /// </remarks>
        /// <param name="elementReference">The element.</param>
        /// <returns>The builder, for chaining.</returns>
        public InputBuilder AddDoubleClickOnElementAction(SharedReference elementReference)
        {
            PointerInputSource pointer = builder.DefaultPointerInputSource;
            return builder.AddClickOnElementAction(elementReference)
                .AddAction(pointer.CreatePointerDown())
                .AddAction(pointer.CreatePointerUp());
        }

        /// <summary>
        /// Adds typing text into the element that has focus, with the default keyboard, as a press and a
        /// release of each character. A character made of several code points, such as an emoji or a
        /// letter with a combining accent, is typed as a single key. A line break (<c>\n</c>, <c>\r</c> or
        /// <c>\r\n</c>) presses <see cref="Keys.Enter"/> and a tab presses <see cref="Keys.Tab"/>, with whatever
        /// effect those keys have on the page, such as submitting a form or moving the focus.
        /// </summary>
        /// <param name="keysToSend">The text, which may include special keys from <see cref="Keys"/>.</param>
        /// <param name="delayBetweenKeys">The time the browser waits between one key and the next. Defaults to no wait.</param>
        /// <returns>The builder, for chaining.</returns>
        public InputBuilder AddSendKeysToActiveElementAction(string keysToSend, TimeSpan delayBetweenKeys = default)
        {
            KeyInputSource keyboard = builder.DefaultKeyInputSource;
            List<string> keys = TextElements.Split(keysToSend);
            for (int i = 0; i < keys.Count; i++)
            {
                if (i > 0 && delayBetweenKeys > TimeSpan.Zero)
                {
                    builder.AddAction(keyboard.CreatePause(delayBetweenKeys));
                }

                builder.AddAction(keyboard.CreateKeyDown(keys[i])).AddAction(keyboard.CreateKeyUp(keys[i]));
            }

            return builder;
        }

        /// <summary>
        /// Adds pressing keys together, with the default keyboard: each is pressed in order, then all are released
        /// in reverse order, as for a shortcut such as <c>AddKeyChordAction(Keys.Control, "a")</c>.
        /// </summary>
        /// <param name="keys">The keys, each a single character or a special key from <see cref="Keys"/>.</param>
        /// <returns>The builder, for chaining.</returns>
        /// <exception cref="ArgumentException">Thrown if a key is null or empty; no action is then added.</exception>
        public InputBuilder AddKeyChordAction(params string[] keys)
        {
            KeyInputSource keyboard = builder.DefaultKeyInputSource;

            // Every press is created before any is added, so a rejected key does not leave earlier ones held down.
            foreach (InputAction press in Array.ConvertAll(keys, keyboard.CreateKeyDown))
            {
                builder.AddAction(press);
            }

            for (int index = keys.Length - 1; index >= 0; index--)
            {
                builder.AddAction(keyboard.CreateKeyUp(keys[index]));
            }

            return builder;
        }

        /// <summary>
        /// Adds dragging one element onto another, with the default pointer.
        /// </summary>
        /// <remarks>
        /// The browser does not scroll to either element. If one is not in view, the browser may reject the actions, or
        /// perform them on something else.
        /// </remarks>
        /// <param name="sourceElement">The element to drag.</param>
        /// <param name="targetElement">The element on which to drop it.</param>
        /// <returns>The builder, for chaining.</returns>
        public InputBuilder AddDragAndDropAction(SharedReference sourceElement, SharedReference targetElement)
        {
            PointerInputSource pointer = builder.DefaultPointerInputSource;
            return builder.AddAction(pointer.CreatePointerMove(0, 0, Origin.Element(new ElementOrigin(sourceElement))))
                .AddAction(pointer.CreatePointerDown())
                .AddAction(pointer.CreatePointerMove(0, 0, Origin.Element(new ElementOrigin(targetElement))))
                .AddAction(pointer.CreatePointerUp());
        }

        /// <summary>
        /// Adds scrolling with the default wheel, over the center of an element or over the top left of the viewport.
        /// </summary>
        /// <remarks>
        /// This turns the wheel over the element, and does not bring the element into view. If it is not in view already,
        /// the browser may reject the actions, or perform them on something else.
        /// </remarks>
        /// <param name="deltaX">The distance to scroll horizontally, in CSS pixels.</param>
        /// <param name="deltaY">The distance to scroll vertically, in CSS pixels.</param>
        /// <param name="elementReference">The element over which to scroll, or <see langword="null"/> for the viewport.</param>
        /// <returns>The builder, for chaining.</returns>
        public InputBuilder AddScrollAction(long deltaX, long deltaY, SharedReference? elementReference = null)
        {
            Origin? origin = elementReference is null ? null : Origin.Element(new ElementOrigin(elementReference));
            return builder.AddAction(builder.DefaultWheelInputSource.CreateScroll(0, 0, deltaX, deltaY, origin));
        }
    }
}
