// <copyright file="AdditionalDataValues.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium;

/// <summary>
/// Reads and writes the values that the extension properties of this package keep in additional data.
/// </summary>
internal static class AdditionalDataValues
{
    /// <summary>
    /// Gets a value, or <see langword="null"/> if there is none.
    /// </summary>
    /// <param name="data">The additional data.</param>
    /// <param name="name">The name of the value.</param>
    /// <returns>The value.</returns>
    public static object? Get(IReadOnlyDictionary<string, object?> data, string name)
    {
        return data.TryGetValue(name, out object? value) ? value : null;
    }

    /// <summary>
    /// Sets a value, or removes it if the new value is <see langword="null"/>.
    /// </summary>
    /// <param name="data">The additional data.</param>
    /// <param name="name">The name of the value.</param>
    /// <param name="value">The new value.</param>
    public static void Set(Dictionary<string, object?> data, string name, object? value)
    {
        if (value is null)
        {
            data.Remove(name);
            return;
        }

        data[name] = value;
    }
}
