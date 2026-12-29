// <copyright file="StorageKeyPartitionDescriptorExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Storage;

using WebDriverBiDi.Storage;

/// <summary>
/// Provides the property that Chromium adds to <see cref="StorageKeyPartitionDescriptor"/>, which is kept in its additional data.
/// </summary>
/// <remarks>
/// Setting the property to <see langword="null"/> removes its value, so that it is not sent.
/// </remarks>
public static class StorageKeyPartitionDescriptorExtensions
{
    extension(StorageKeyPartitionDescriptor descriptor)
    {
        /// <summary>
        /// Gets or sets a value indicating whether the partition is that of frames with an ancestor of another site. When
        /// <see langword="null"/>, commands that find cookies match both kinds of partition, and setting a cookie uses
        /// <see langword="false"/>. Setting a cookie with this property also needs
        /// <c>SourceOrigin</c>, or the cookie's own <c>PartitionKey</c>.
        /// </summary>
        public bool? HasCrossSiteAncestor
        {
            get => AdditionalDataValues.Get(descriptor.AdditionalData, "goog:hasCrossSiteAncestor") as bool?;
            set => AdditionalDataValues.Set(descriptor.AdditionalData, "goog:hasCrossSiteAncestor", value);
        }
    }
}
