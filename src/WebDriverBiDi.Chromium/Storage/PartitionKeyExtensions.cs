// <copyright file="PartitionKeyExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Storage;

using WebDriverBiDi.Storage;

/// <summary>
/// Provides the property that Chromium adds to <see cref="PartitionKey"/>, which is kept in its additional data.
/// </summary>
public static class PartitionKeyExtensions
{
    extension(PartitionKey partitionKey)
    {
        /// <summary>
        /// Gets a value indicating whether the partition is that of frames with an ancestor of another site, or
        /// <see langword="null"/> if the command did not specify it.
        /// </summary>
        public bool? HasCrossSiteAncestor => AdditionalDataValues.Get(partitionKey.AdditionalData, "goog:hasCrossSiteAncestor") as bool?;
    }
}
