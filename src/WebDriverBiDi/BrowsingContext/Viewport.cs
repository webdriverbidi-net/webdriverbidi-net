// <copyright file="Viewport.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.BrowsingContext;

using System.Text.Json.Serialization;

/// <summary>
/// Represents the dimensions of a viewport.
/// </summary>
public class Viewport
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Viewport"/> class.
    /// </summary>
    /// <param name="width">The width of the viewport.</param>
    /// <param name="height">The height of the viewport.</param>
    public Viewport(ulong width, ulong height)
    {
        this.Width = width;
        this.Height = height;
    }

    /// <summary>
    /// Gets a <see cref="Viewport"/> object that indicates the viewport should be reset to the default.
    /// </summary>
    /// <remarks>
    /// The returned instance is a sentinel: it serializes as <see langword="null"/> to request the
    /// default viewport, so any value assigned to <see cref="Height"/> or <see cref="Width"/> on it
    /// is ignored rather than sent. To set an explicit size, construct a <see cref="Viewport"/> with
    /// its width and height instead.
    /// </remarks>
    public static Viewport ResetToDefaultViewport => new(0, 0) { IsResetViewport = true };

    /// <summary>
    /// Gets or sets the width of the viewport.
    /// </summary>
    [JsonPropertyName("width")]
    public ulong Width { get; set; }

    /// <summary>
    /// Gets or sets the height of the viewport.
    /// </summary>
    [JsonPropertyName("height")]
    public ulong Height { get; set; }

    /// <summary>
    /// Gets a value indicating whether to reset the viewport to its default size.
    /// </summary>
    [JsonIgnore]
    internal bool IsResetViewport { get; private set; }
}
