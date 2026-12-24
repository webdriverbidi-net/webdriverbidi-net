// <copyright file="StringEnumUnmatchedValueAttribute.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

/// <summary>
/// Marks an enumerated type with string values with the enumerated value to
/// be used if the serialized value does not match one of the enumerated values.
/// </summary>
/// <remarks>
/// The attribute is not generic because .NET Framework cannot read a generic attribute, nor any other
/// attribute of a type that carries one. The value must be a member of the enumerated type the
/// attribute is applied to; <see cref="StringEnumValueConverter{T}"/> throws
/// <see cref="InvalidCastException"/> otherwise.
/// </remarks>
[AttributeUsage(AttributeTargets.Enum, Inherited = false, AllowMultiple = false)]
public sealed class StringEnumUnmatchedValueAttribute : Attribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StringEnumUnmatchedValueAttribute"/> class.
    /// </summary>
    /// <param name="unmatchedValue">
    /// The enumerated value to return if a string value does not match one of the
    /// enumerated options.
    /// </param>
    public StringEnumUnmatchedValueAttribute(object unmatchedValue)
    {
        this.UnmatchedValue = unmatchedValue;
    }

    /// <summary>
    /// Gets the enumerated value to return if the string value does not match one of the enumerated options.
    /// </summary>
    public object UnmatchedValue { get; }
}
