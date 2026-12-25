// <copyright file="CookieFilter.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Storage;

using System.Text.Json.Serialization;
using WebDriverBiDi.Internal;
using WebDriverBiDi.Network;

/// <summary>
/// Object containing data for querying for existing cookies.
/// </summary>
public class CookieFilter
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CookieFilter"/> class.
    /// </summary>
    public CookieFilter()
    {
    }

    /// <summary>
    /// Gets or sets the name to use in querying for cookies.
    /// </summary>
    [JsonPropertyName("name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the value to use in querying for cookies.
    /// </summary>
    [JsonPropertyName("value")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BytesValue? Value { get; set; }

    /// <summary>
    /// Gets or sets the domain to use in querying for cookies.
    /// </summary>
    [JsonPropertyName("domain")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Domain { get; set; }

    /// <summary>
    /// Gets or sets the path to use in querying for cookies.
    /// </summary>
    [JsonPropertyName("path")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Path { get; set; }

    /// <summary>
    /// Gets or sets the byte length of the cookie when serialized in an HTTP cookie header
    /// to use in querying for cookies.
    /// </summary>
    [JsonPropertyName("size")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ulong? Size { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the cookie is only available via HTTP headers
    /// to use in querying for cookies.
    /// </summary>
    [JsonPropertyName("httpOnly")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? HttpOnly { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the cookie is secure, delivered via an
    /// encrypted connection like HTTPS to use in querying for cookies.
    /// </summary>
    [JsonPropertyName("secure")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Secure { get; set; }

    /// <summary>
    /// Gets or sets the SameSite policy of the cookie to use in querying for cookies.
    /// </summary>
    [JsonPropertyName("sameSite")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CookieSameSiteValue? SameSite { get; set; }

    /// <summary>
    /// Gets or sets the expiration time of the cookie for querying cookies.
    /// </summary>
    /// <remarks>
    /// The protocol expresses the time as whole seconds since the Unix epoch, so a value set here is truncated to
    /// the second, and a value that is not UTC is converted to UTC first; setting a value before the epoch throws.
    /// <see cref="DateTime.MaxValue"/>, the usual way to say "never expires", is taken as UTC whatever the local time
    /// zone, so it is stored as the last whole second of 9999, and reads back as that second. The value read is always UTC.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is before the Unix epoch.</exception>
    [JsonIgnore]
    public DateTime? Expires
    {
        get
        {
            if (this.EpochExpires.HasValue)
            {
                return DateTimeUtilities.FromUnixEpochSeconds(this.EpochExpires.Value);
            }

            return null;
        }

        set
        {
            if (value.HasValue)
            {
                // Normalize to UTC before converting to epoch seconds; a DateTime with Kind Local
                // (or Unspecified, which ToUniversalTime treats as local) would otherwise be sent as
                // the wrong instant, offset by the local UTC offset. DateTime.MaxValue is kept as the
                // last instant of 9999 in every time zone.
                DateTime utcValue = DateTimeUtilities.ToUtcExpiry(value.Value);
                if (utcValue < DateTimeUtilities.UnixEpoch)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), "Cookie expiration must be at or after the Unix epoch (1 January 1970 00:00:00 UTC).");
                }

                this.EpochExpires = DateTimeUtilities.ToUnixEpochSeconds(utcValue);
            }
            else
            {
                this.EpochExpires = null;
            }
        }
    }

    /// <summary>
    /// Gets the dictionary containing extra data to use in querying for cookies.
    /// </summary>
    /// <remarks>
    /// An entry may not reuse the name of a property this type already serializes; doing so would write that name
    /// twice in the same JSON object, and a JSON object with a duplicate name has no defined meaning. Sending a
    /// command that contains such an entry throws <see cref="WebDriverBiDiSerializationException"/> rather than
    /// emitting the ambiguous payload. Set the typed property instead.
    /// </remarks>
    [JsonExtensionData]
    public Dictionary<string, object?> AdditionalData { get; } = [];

    /// <summary>
    /// Gets or sets the expiration time of the cookie as the total number of seconds
    /// elapsed since the start of the Unix epoch (1 January 1970 12:00AM UTC) to use in
    /// querying for cookies.
    /// </summary>
    [JsonPropertyName("expiry")]
    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal ulong? EpochExpires { get; set; }
}
