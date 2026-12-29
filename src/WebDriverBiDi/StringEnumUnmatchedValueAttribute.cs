// <copyright file="StringEnumUnmatchedValueAttribute.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

/// <summary>
/// Marks the member of an enumerated type with string values to be used
/// if the serialized value does not match one of the enumerated values.
/// </summary>
/// <remarks>
/// At most one member of an enumerated type may carry this attribute; <see cref="StringEnumValueConverter{T}"/>
/// throws <see cref="InvalidOperationException"/> otherwise.
/// </remarks>
[AttributeUsage(AttributeTargets.Field, Inherited = false, AllowMultiple = false)]
public sealed class StringEnumUnmatchedValueAttribute : Attribute
{
}
