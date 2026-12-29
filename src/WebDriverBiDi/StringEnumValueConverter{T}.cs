// <copyright file="StringEnumValueConverter{T}.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using System.Diagnostics.CodeAnalysis;
using System.Reflection;

/// <summary>
/// Converter for enumerated types that are represented as strings in JSON. This converter
/// supports the use of the <see cref="StringEnumValueAttribute"/> to specify custom string
/// values for enumerated values, the <see cref="StringEnumUnmatchedValueAttribute"/>
/// to specify a default value if the supplied string does not match any of the enumerated
/// values, and the <see cref="StringEnumNullSentinelValueAttribute"/> to specify a value
/// that is serialized as a JSON <see langword="null"/>.
/// </summary>
/// <typeparam name="T">An enumerated type.</typeparam>
public class StringEnumValueConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] T>
    where T : struct, Enum
{
    // Built through a factory rather than Lazy<T>'s parameterless constructor, which activates the type by
    // reflection and so would wrap the InvalidOperationException the constructor documents in a TargetInvocationException.
    private static readonly Lazy<StringEnumValueConverter<T>> SharedInstance = new(static () => new StringEnumValueConverter<T>());

    private readonly T? defaultValue;
    private readonly Dictionary<T, string> enumValuesToStrings = [];
    private readonly Dictionary<string, T> stringToEnumValues = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="StringEnumValueConverter{T}"/> class.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when more than one member of <typeparamref name="T"/> has the <see cref="StringEnumUnmatchedValueAttribute"/>,
    /// or more than one has the <see cref="StringEnumNullSentinelValueAttribute"/>.
    /// </exception>
    public StringEnumValueConverter()
    {
        // Read the fields rather than calling Enum.GetValues(typeof(T)), which under native AOT needs a T[] type that
        // trimming may have removed. A .NET 8 or 9 application published that way uses the .NET Standard 2.0 build.
        foreach (FieldInfo member in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            T value = (T)member.GetValue(null)!;
            string valueAsString = member.Name.ToLowerInvariant();
            StringEnumValueAttribute? attribute = member.GetCustomAttribute<StringEnumValueAttribute>();
            if (attribute is not null)
            {
                valueAsString = attribute.Value;
            }

            if (member.IsDefined(typeof(StringEnumUnmatchedValueAttribute), false))
            {
                ThrowIfAlreadyMarked(this.defaultValue, nameof(StringEnumUnmatchedValueAttribute));
                this.defaultValue = value;
            }

            if (member.IsDefined(typeof(StringEnumNullSentinelValueAttribute), false))
            {
                ThrowIfAlreadyMarked(this.NullSentinelValue, nameof(StringEnumNullSentinelValueAttribute));
                this.NullSentinelValue = value;
            }

            this.stringToEnumValues[valueAsString] = value;

            // Where several members share a value, the first one declared supplies its string.
            if (!this.enumValuesToStrings.ContainsKey(value))
            {
                this.enumValuesToStrings[value] = valueAsString;
            }
        }
    }

    /// <summary>
    /// Gets the value indicating a null should be serialized in JSON, if any.
    /// </summary>
    public T? NullSentinelValue { get; }

    /// <summary>
    /// Gets the conversion table for <typeparamref name="T"/> shared by the whole library.
    /// </summary>
    /// <remarks>
    /// Building the table reads the attributes of every member of <typeparamref name="T"/> by
    /// reflection, and the result is immutable, so the library builds one table per enumerated type
    /// and shares it rather than having each consumer construct a duplicate. It lives here, beside
    /// the table it caches, so that a consumer needing a conversion does not have to reach through
    /// an unrelated concern to obtain one.
    /// </remarks>
    internal static StringEnumValueConverter<T> Shared => SharedInstance.Value;

    /// <summary>
    /// Gets the enumerated value corresponding to the specified string. If the string does
    /// not match any of the enumerated values, and there is no default value specified,
    /// this method will throw an exception.
    /// </summary>
    /// <param name="stringValue">The string value to convert.</param>
    /// <returns>The enumerated value.</returns>
    /// <exception cref="ArgumentException">Thrown when the string value does not match any enumerated value.</exception>
    public T GetValue(string stringValue)
    {
        if (this.TryGetValue(stringValue, out T value))
        {
            return value;
        }

        if (this.defaultValue is not null)
        {
            return this.defaultValue.Value;
        }

        throw new ArgumentException($"Unable to convert string '{stringValue}' to value of type '{typeof(T)}'.");
    }

    /// <summary>
    /// Tries to get the enumerated value corresponding to the specified string.
    /// </summary>
    /// <param name="stringValue">The string value to convert.</param>
    /// <param name="value">The enumerated value.</param>
    /// <returns><see langword="true"/> if the string value matches an enumerated value; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(string stringValue, out T value)
    {
        return this.stringToEnumValues.TryGetValue(stringValue, out value);
    }

    /// <summary>
    /// Gets the string corresponding to the specified enumerated value. If the
    /// enumerated value does not match any of the defined values, this method
    /// will throw an exception.
    /// </summary>
    /// <param name="value">The enumerated value.</param>
    /// <returns>The string value.</returns>
    /// <exception cref="ArgumentException">Thrown when the enumerated value does not match any defined value.</exception>
    public string GetString(T value)
    {
        if (this.enumValuesToStrings.TryGetValue(value, out string? stringValue))
        {
            return stringValue;
        }

        throw new ArgumentException($"Unable to convert value '{value}' of type '{typeof(T)}' to a string.");
    }

    private static void ThrowIfAlreadyMarked(T? markedValue, string attributeName)
    {
        if (markedValue is not null)
        {
            throw new InvalidOperationException($"More than one member of enum type '{typeof(T)}' has the {attributeName} applied.");
        }
    }
}
