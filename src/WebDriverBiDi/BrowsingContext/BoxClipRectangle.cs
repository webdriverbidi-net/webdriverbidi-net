// <copyright file="BoxClipRectangle.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.BrowsingContext;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Represents a box-based clipping rectangle for a screenshot.
/// </summary>
public class BoxClipRectangle : ClipRectangle
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoxClipRectangle"/> class.
    /// </summary>
    /// <param name="x">The X coordinate of the clip rectangle.</param>
    /// <param name="y">The Y coordinate of the clip rectangle.</param>
    /// <param name="width">The width of the clip rectangle.</param>
    /// <param name="height">The height of the clip rectangle.</param>
    public BoxClipRectangle(double x, double y, double width, double height)
        : base()
    {
        this.X = x;
        this.Y = y;
        this.Width = width;
        this.Height = height;
    }

    /// <summary>
    /// Gets the type of clip rectangle.
    /// </summary>
    [JsonPropertyName("type")]
    public override string Type => "box";

    /// <summary>
    /// Gets or sets the X coordinate of the clip rectangle relative to the left edge of the area the
    /// screenshot captures: the visual viewport, or the whole document when
    /// <see cref="CaptureScreenshotCommandParameters.Origin"/> is <see cref="ScreenshotOrigin.Document"/>.
    /// </summary>
    [JsonPropertyName("x")]
    [JsonConverter(typeof(FixedDoubleJsonConverter))]
    public double X { get; set; }

    /// <summary>
    /// Gets or sets the Y coordinate of the clip rectangle relative to the top edge of the area the
    /// screenshot captures: the visual viewport, or the whole document when
    /// <see cref="CaptureScreenshotCommandParameters.Origin"/> is <see cref="ScreenshotOrigin.Document"/>.
    /// </summary>
    [JsonPropertyName("y")]
    [JsonConverter(typeof(FixedDoubleJsonConverter))]
    public double Y { get; set; }

    /// <summary>
    /// Gets or sets the width of the clip rectangle.
    /// </summary>
    [JsonPropertyName("width")]
    [JsonConverter(typeof(FixedDoubleJsonConverter))]
    public double Width { get; set; }

    /// <summary>
    /// Gets or sets the height of the clip rectangle.
    /// </summary>
    [JsonPropertyName("height")]
    [JsonConverter(typeof(FixedDoubleJsonConverter))]
    public double Height { get; set; }
}
