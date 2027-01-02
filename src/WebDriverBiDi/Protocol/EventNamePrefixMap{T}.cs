// <copyright file="EventNamePrefixMap{T}.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Protocol;

using System.Diagnostics.CodeAnalysis;

/// <summary>
/// Maps event name prefixes to the values registered for them. No prefix in the map contains another, so
/// at most one matches any event name.
/// </summary>
/// <typeparam name="T">The type of the registered values.</typeparam>
internal sealed class EventNamePrefixMap<T>
    where T : class
{
    private readonly object writeLock = new();

    // Replaced rather than modified, so that a lookup needs no lock.
    // Note: Interlocked operations provide necessary memory barriers; volatile keyword not required.
    private KeyValuePair<string, T>[] entries = [];

    /// <summary>
    /// Adds a value for a prefix.
    /// </summary>
    /// <param name="eventNamePrefix">The prefix, which must end in a period.</param>
    /// <param name="value">The value to add.</param>
    /// <exception cref="ArgumentException">Thrown when the prefix is <see langword="null"/>, does not end in a period, or overlaps a prefix already in the map.</exception>
    public void Add(string eventNamePrefix, T value)
    {
        if (eventNamePrefix is null || !eventNamePrefix.EndsWith(".", StringComparison.Ordinal))
        {
            throw new ArgumentException("Event name prefix must end in a period ('.')", nameof(eventNamePrefix));
        }

        lock (this.writeLock)
        {
            foreach (KeyValuePair<string, T> entry in this.entries)
            {
                if (entry.Key.StartsWith(eventNamePrefix, StringComparison.Ordinal) || eventNamePrefix.StartsWith(entry.Key, StringComparison.Ordinal))
                {
                    throw new ArgumentException($"The event name prefix '{eventNamePrefix}' overlaps the prefix '{entry.Key}', which has already been registered.", nameof(eventNamePrefix));
                }
            }

            Interlocked.Exchange(ref this.entries, [.. this.entries, new KeyValuePair<string, T>(eventNamePrefix, value)]);
        }
    }

    /// <summary>
    /// Removes the value registered for a prefix.
    /// </summary>
    /// <param name="eventNamePrefix">The prefix, exactly as it was added.</param>
    public void Remove(string eventNamePrefix)
    {
        lock (this.writeLock)
        {
            List<KeyValuePair<string, T>> remainingEntries = [];
            foreach (KeyValuePair<string, T> entry in this.entries)
            {
                if (entry.Key != eventNamePrefix)
                {
                    remainingEntries.Add(entry);
                }
            }

            Interlocked.Exchange(ref this.entries, [.. remainingEntries]);
        }
    }

    /// <summary>
    /// Gets the value registered for the prefix that an event name begins with.
    /// </summary>
    /// <param name="eventName">The event name.</param>
    /// <param name="value">When this method returns <see langword="true"/>, the registered value.</param>
    /// <returns><see langword="true"/> if a prefix matches; otherwise, <see langword="false"/>.</returns>
    public bool TryGetValue(string eventName, [NotNullWhen(true)] out T? value)
    {
        // The null! arguments are never stored, because the field is never null.
        foreach (KeyValuePair<string, T> entry in Interlocked.CompareExchange(ref this.entries, null!, null!))
        {
            if (eventName.StartsWith(entry.Key, StringComparison.Ordinal))
            {
                value = entry.Value;
                return true;
            }
        }

        value = null;
        return false;
    }
}
