// <copyright file="StringEnumNullSentinelValueAttribute.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

/// <summary>
/// Marks the member of an enumerated type with string values that is serialized as a JSON
/// <see langword="null"/> rather than as a string, allowing it to express a protocol "reset" value.
/// </summary>
/// <remarks>
/// At most one member of an enumerated type may carry this attribute; <see cref="StringEnumValueConverter{T}"/>
/// throws <see cref="InvalidOperationException"/> otherwise.
/// </remarks>
[AttributeUsage(AttributeTargets.Field, Inherited = false, AllowMultiple = false)]
public sealed class StringEnumNullSentinelValueAttribute : Attribute
{
}
