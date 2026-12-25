// <copyright file="LocalArgumentValue.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Script;

using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;

/// <summary>
/// Represents a <see cref="LocalValue"/> for use as an argument in script execution, in particular,
/// one built from local .NET data to be serialized to JSON according to the WebDriver BiDi protocol.
/// Every such value has a type, but not every one has a value: <see cref="LocalValue.Undefined"/> and
/// <see cref="LocalValue.Null"/> are represented by this class and carry no value. References to objects
/// that already exist on the remote end, and channels, are represented by <see cref="RemoteReference"/>
/// and <see cref="ChannelValue"/>.
/// </summary>
public record LocalArgumentValue : LocalValue
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LocalArgumentValue"/> class.
    /// </summary>
    /// <param name="argType">The type of value represented by this LocalValue.</param>
    internal LocalArgumentValue(string argType)
        : base()
    {
        this.Type = argType;
    }

    /// <summary>
    /// Gets the type of this LocalValue.
    /// </summary>
    [JsonPropertyName("type")]
    public string Type { get; internal set; }

    /// <summary>
    /// Gets the object containing the value of this LocalValue.
    /// </summary>
    [JsonIgnore]
    public object? Value { get; internal set; }

    /// <summary>
    /// Gets the object containing the value of this LocalValue for serialization purposes.
    /// </summary>
    [JsonPropertyName("value")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal object? SerializableValue
    {
        get
        {
            if (this.Type == "number")
            {
                return this.GetSerializedNumericValue();
            }

            if (this.Type == "bigint")
            {
                // Note that static methods creating BigInteger values should
                // not allow a null value in the argValue member.
                return ((BigInteger)this.Value!).ToString(CultureInfo.InvariantCulture);
            }

            if (this.Type == "date")
            {
                // Note that static methods creating DateTime values should
                // not allow a null value in the argValue member. Normalize to UTC (a Local or
                // Unspecified DateTime would otherwise be written with a 'Z' suffix denoting the
                // wrong instant), and format with the invariant culture so the value is not affected
                // by a non-Gregorian current culture.
                return ((DateTime)this.Value!).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            }

            if (this.Type == "map" || this.Type == "object")
            {
                // Objects and maps are serialized in the protocol as lists of
                // key-value pairs. Keys must be either string or LocalValue.
                List<object> serializablePairList = [];
                switch (this.Value)
                {
                    case Dictionary<string, LocalValue> stringKeyedDictionary:
                        foreach (KeyValuePair<string, LocalValue> pair in stringKeyedDictionary)
                        {
                            serializablePairList.Add(new List<object> { pair.Key, pair.Value });
                        }

                        break;

                    case Dictionary<LocalValue, LocalValue> localValueKeyedDictionary:
                        foreach (KeyValuePair<LocalValue, LocalValue> pair in localValueKeyedDictionary)
                        {
                            serializablePairList.Add(new List<object> { pair.Key, pair.Value });
                        }

                        break;

                    case Dictionary<object, LocalValue> objectKeyedDictionary:
                        foreach (KeyValuePair<object, LocalValue> pair in objectKeyedDictionary)
                        {
                            if (pair.Key is not string and not LocalValue)
                            {
                                // The factory validated the keys, but holds the caller's dictionary, which may have been
                                // changed since. A serialization exception lets the transport name the failing command.
                                throw new WebDriverBiDiSerializationException($"Map/object keys must be either a string or a LocalValue; got {pair.Key.GetType().FullName}");
                            }

                            serializablePairList.Add(new List<object> { pair.Key, pair.Value });
                        }

                        break;
                }

                return serializablePairList;
            }

            return this.Value;
        }
    }

    private object? GetSerializedNumericValue()
    {
        double? doubleValue = this.Value as double?;
        if (doubleValue is not null && doubleValue.HasValue)
        {
            if (double.IsNaN(doubleValue.Value))
            {
                return "NaN";
            }
            else if (double.IsPositiveInfinity(doubleValue.Value))
            {
                return "Infinity";
            }
            else if (double.IsNegativeInfinity(doubleValue.Value))
            {
                return "-Infinity";
            }
            else if (doubleValue.Value == 0.0 && BitConverter.DoubleToInt64Bits(doubleValue.Value) == BitConverter.DoubleToInt64Bits(-0.0))
            {
                return "-0";
            }
        }

        return this.Value;
    }
}
