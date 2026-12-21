// <copyright file="ScrollIntoViewAlignment.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Provides values about the alignment for scrolling an element into view during an action sequence.
/// </summary>
[JsonConverter(typeof(EnumValueJsonConverter<ScrollIntoViewAlignment>))]
public enum ScrollIntoViewAlignment
{
    /// <summary>
    /// Scroll the element to the start edge of the container on that axis (top or left, for left-to-right languages).
    /// </summary>
    Start,

    /// <summary>
    /// Scroll the element to the end edge of the container on that axis (bottom or right, for left-to-right languages).
    /// </summary>
    End,

    /// <summary>
    /// Scroll the element to the center of the container.
    /// </summary>
    Center,

    /// <summary>
    /// Scroll the element to the nearest edge of the container to bring it into view.
    /// </summary>
    Nearest,
}
