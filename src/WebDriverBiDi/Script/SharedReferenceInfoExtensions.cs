// <copyright file="SharedReferenceInfoExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Script;

/// <summary>
/// Extension methods for <see cref="SharedReferenceInfo"/>.
/// </summary>
public static class SharedReferenceInfoExtensions
{
    /// <summary>
    /// Converts a received reference to a mutable <see cref="SharedReference"/> for use as an argument
    /// to subsequent commands. Any additional properties received with the reference are copied to the
    /// <see cref="RemoteReference.AdditionalData"/> of the returned reference.
    /// </summary>
    /// <param name="info">The received reference to convert.</param>
    /// <returns>A <see cref="SharedReference"/> representing the received reference.</returns>
    public static SharedReference ToSharedReference(this SharedReferenceInfo info)
    {
        SharedReference reference = new(info.SharedId) { Handle = info.Handle };
        foreach (KeyValuePair<string, object?> entry in info.AdditionalData.ToWritableCopy())
        {
            reference.AdditionalData[entry.Key] = entry.Value;
        }

        return reference;
    }
}
