// <copyright file="PointerMoveAction.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// An action to send a pointer move on a pointer device.
/// </summary>
public class PointerMoveAction : PointerAction, IPointerSourceAction
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PointerMoveAction"/> class.
    /// </summary>
    /// <param name="x">The horizontal distance of the move, measured in pixels from the origin point.</param>
    /// <param name="y">The vertical distance of the move, measured in pixels from the origin point.</param>
    public PointerMoveAction(double x, double y)
        : base()
    {
        this.X = x;
        this.Y = y;
    }

    /// <summary>
    /// Gets the type of the action.
    /// </summary>
    [JsonPropertyName("type")]
    public string Type { get; } = "pointerMove";

    /// <summary>
    /// Gets or sets the horizontal distance of the move, measured in pixels from the origin point.
    /// </summary>
    [JsonPropertyName("x")]
    [JsonConverter(typeof(FixedDoubleJsonConverter))]
    public double X { get; set; }

    /// <summary>
    /// Gets or sets the vertical distance of the move, measured in pixels from the origin point.
    /// </summary>
    [JsonPropertyName("y")]
    [JsonConverter(typeof(FixedDoubleJsonConverter))]
    public double Y { get; set; }

    /// <summary>
    /// Gets or sets the duration of the move.
    /// </summary>
    /// <remarks>
    /// Valid values for this property are greater than or equal to zero, as the protocol transmits the
    /// duration as an unsigned integer number of milliseconds. Unlike properties whose range the remote
    /// end enforces, a negative value is rejected by this property, because a negative duration cannot be
    /// represented on the wire.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when set to a negative <see cref="TimeSpan"/>.</exception>
    [JsonIgnore]
    public TimeSpan? Duration
    {
        get;
        set
        {
            if (value is not null && value.Value < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Duration must not be negative.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets or sets the origin of the move.
    /// </summary>
    [JsonIgnore]
    public Origin? Origin { get; set; }

    /// <summary>
    /// Gets the duration, in milliseconds, of the move for serialization purposes.
    /// </summary>
    [JsonPropertyName("duration")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal ulong? SerializableDuration
    {
        get
        {
            if (this.Duration is null)
            {
                return null;
            }

            return Convert.ToUInt64(this.Duration.Value.TotalMilliseconds);
        }
    }

    /// <summary>
    /// Gets the serializable origin of the move.
    /// </summary>
    [JsonPropertyName("origin")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal object? SerializableOrigin
    {
        get
        {
            if (this.Origin is null)
            {
                return null;
            }

            return this.Origin.Value;
        }
    }
}
