// <copyright file="StringEnumNullSentinelValueAttribute.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

/// <summary>
/// Marks an enumerated type with string values with the enumerated value to
/// use to signal a null should be written to the JSON serialization.
/// </summary>
/// <remarks>
/// The attribute is not generic because .NET Framework cannot read a generic attribute, nor any other
/// attribute of a type that carries one. The value must be a member of the enumerated type the
/// attribute is applied to; <see cref="StringEnumValueConverter{T}"/> throws
/// <see cref="InvalidCastException"/> otherwise.
/// </remarks>
[AttributeUsage(AttributeTargets.Enum, Inherited = false, AllowMultiple = false)]
public sealed class StringEnumNullSentinelValueAttribute : Attribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StringEnumNullSentinelValueAttribute"/> class.
    /// </summary>
    /// <param name="nullSentinelValue">
    /// The enumerated value to indicate a null value should be serialized.
    /// </param>
    public StringEnumNullSentinelValueAttribute(object nullSentinelValue)
    {
        this.NullSentinelValue = nullSentinelValue;
    }

    /// <summary>
    /// Gets the enumerated value that is serialized as a JSON <see langword="null"/> rather
    /// than as a string, allowing an enum member to express a protocol "reset" value.
    /// </summary>
    public object NullSentinelValue { get; }
}
