// <copyright file="CapabilitiesResultExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Session;

using WebDriverBiDi.Session;

/// <summary>
/// Provides the properties that Firefox adds to <see cref="CapabilitiesResult"/>, which are kept in its additional capabilities.
/// </summary>
/// <remarks>
/// A property is <see langword="null"/> if the browser did not send the value, or sent one that this package does not
/// know. The additional capabilities hold whatever was sent.
/// </remarks>
public static class CapabilitiesResultExtensions
{
    extension(CapabilitiesResult capabilities)
    {
        /// <summary>
        /// Gets the ID of the Firefox build, such as <c>20261218144139</c>.
        /// </summary>
        public string? BuildId => AdditionalDataValues.Get(capabilities.AdditionalCapabilities, "moz:buildID") as string;

        /// <summary>
        /// Gets a value indicating whether Firefox is running without a visible window.
        /// </summary>
        public bool? IsHeadless => AdditionalDataValues.Get(capabilities.AdditionalCapabilities, "moz:headless") as bool?;

        /// <summary>
        /// Gets the version of the operating system.
        /// </summary>
        public string? PlatformVersion => AdditionalDataValues.Get(capabilities.AdditionalCapabilities, "moz:platformVersion") as string;

        /// <summary>
        /// Gets the ID of the Firefox process, on the machine that runs it.
        /// </summary>
        public long? ProcessId => AdditionalDataValues.Get(capabilities.AdditionalCapabilities, "moz:processID") as long?;

        /// <summary>
        /// Gets the path of the profile directory, on the machine that runs Firefox, or <c>&lt;protected&gt;</c> if Firefox withholds it.
        /// </summary>
        public string? ProfilePath => AdditionalDataValues.Get(capabilities.AdditionalCapabilities, "moz:profile") as string;

        /// <summary>
        /// Gets the time to wait for Firefox to shut down before ending its process.
        /// </summary>
        public TimeSpan? ShutdownTimeout => AdditionalDataValues.Get(capabilities.AdditionalCapabilities, "moz:shutdownTimeout") is long and >= long.MinValue / TimeSpan.TicksPerMillisecond and <= long.MaxValue / TimeSpan.TicksPerMillisecond and long milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null;

        /// <summary>
        /// Gets the ID of the user context that the session is limited to, if any.
        /// </summary>
        public string? UserContextId => AdditionalDataValues.Get(capabilities.AdditionalCapabilities, "moz:userContext") as string;
    }
}
