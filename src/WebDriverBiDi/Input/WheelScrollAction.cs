// <copyright file="WheelScrollAction.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

using System.Text.Json.Serialization;

/// <summary>
/// An action to scroll a wheel device.
/// </summary>
public class WheelScrollAction : IWheelSourceAction
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WheelScrollAction"/> class.
    /// </summary>
    /// <param name="x">The horizontal position of the action.</param>
    /// <param name="y">The vertical position of the action.</param>
    /// <param name="deltaX">The horizontal change for the action.</param>
    /// <param name="deltaY">The vertical change for the action.</param>
    public WheelScrollAction(long x, long y, long deltaX, long deltaY)
    {
        this.X = x;
        this.Y = y;
        this.DeltaX = deltaX;
        this.DeltaY = deltaY;
    }

    /// <summary>
    /// Gets the type of the action.
    /// </summary>
    [JsonPropertyName("type")]
    public string Type { get; } = "scroll";

    /// <summary>
    /// Gets or sets the horizontal position of the action.
    /// </summary>
    [JsonPropertyName("x")]
    public long X { get; set; }

    /// <summary>
    /// Gets or sets the vertical position of the action.
    /// </summary>
    [JsonPropertyName("y")]
    public long Y { get; set; }

    /// <summary>
    /// Gets or sets the horizontal change for the action.
    /// </summary>
    [JsonPropertyName("deltaX")]
    public long DeltaX { get; set; }

    /// <summary>
    /// Gets or sets the vertical change for the action.
    /// </summary>
    [JsonPropertyName("deltaY")]
    public long DeltaY { get; set; }

    /// <summary>
    /// Gets or sets the duration of the scroll.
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
    /// Gets or sets the origin of the scroll.
    /// </summary>
    /// <remarks>
    /// The origin must be <see cref="Origin.Viewport"/>, which is the default, or an element. The remote end
    /// rejects <see cref="Origin.Pointer"/> with an <c>invalid argument</c> error, because a wheel has no
    /// pointer position.
    /// </remarks>
    [JsonIgnore]
    public Origin? Origin { get; set; }

    /// <summary>
    /// Gets the duration, in milliseconds, of the scroll for serialization purposes.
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
    /// Gets the serializable origin of the scroll.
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
