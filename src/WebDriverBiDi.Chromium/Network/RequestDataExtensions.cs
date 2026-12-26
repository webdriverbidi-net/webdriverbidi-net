// <copyright file="RequestDataExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Network;

using WebDriverBiDi.Network;

/// <summary>
/// Provides the properties that Chromium adds to <see cref="RequestData"/>, which are kept in its additional data.
/// </summary>
/// <remarks>
/// A property is <see langword="null"/> if the browser did not send the value, or sent one that this package does not
/// know. The additional data holds whatever was sent.
/// </remarks>
public static class RequestDataExtensions
{
    extension(RequestData request)
    {
        /// <summary>
        /// Gets a value indicating whether the request has a body. It can be <see langword="true"/> while
        /// <c>PostData</c> is <see langword="null"/>, when the body is too long to include.
        /// </summary>
        public bool? HasPostData => AdditionalDataValues.Get(request.AdditionalData, "goog:hasPostData") as bool?;

        /// <summary>
        /// Gets the body of the request.
        /// </summary>
        public string? PostData => AdditionalDataValues.Get(request.AdditionalData, "goog:postData") as string;

        /// <summary>
        /// Gets the type of the requested resource, as the Chrome DevTools Protocol names it, such as <c>Document</c>.
        /// </summary>
        public string? ResourceType => AdditionalDataValues.Get(request.AdditionalData, "goog:resourceType") as string;
    }
}
