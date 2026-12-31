// <copyright file="WebDriverBiDiLoggingExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace Microsoft.Extensions.Logging;

using System.Diagnostics.Tracing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WebDriverBiDi.Logging;

/// <summary>
/// Extension methods for adding WebDriver BiDi diagnostic logging to ILoggingBuilder.
/// </summary>
public static class WebDriverBiDiLoggingExtensions
{
    /// <summary>
    /// Adds WebDriver BiDi diagnostic event logging to the logging pipeline.
    /// This enables WebDriverBiDi EventSource events to be captured by ILogger.
    /// </summary>
    /// <param name="builder">The <see cref="ILoggingBuilder"/> to add logging to.</param>
    /// <returns>The <see cref="ILoggingBuilder"/> so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is null.</exception>
    /// <remarks>
    /// <para>
    /// This method registers a singleton <see cref="WebDriverBiDiEventSourceLogger"/> that listens
    /// to WebDriverBiDi diagnostic events and forwards them to the configured logging infrastructure.
    /// </para>
    /// <para>
    /// By default, captures events at <see cref="EventLevel.Informational"/> and above.
    /// Use the overload to specify a different minimum event level.
    /// </para>
    /// <para>
    /// <strong>Example:</strong>
    /// </para>
    /// <code>
    /// services.AddLogging(builder =>
    /// {
    ///     builder.AddConsole();
    ///     builder.AddWebDriverBiDi();
    /// });
    /// </code>
    /// <para>
    /// <strong>Registered once (first call wins):</strong> the listener is registered with
    /// <c>TryAddSingleton</c>, so only the first <c>AddWebDriverBiDi</c> call on a given service
    /// collection takes effect. A later call — including the level-taking overload — is silently
    /// ignored, and the level from the first call remains in effect. Call this method a single time.
    /// </para>
    /// </remarks>
    public static ILoggingBuilder AddWebDriverBiDi(this ILoggingBuilder builder)
    {
        return builder.AddWebDriverBiDi(EventLevel.Informational);
    }

    /// <summary>
    /// Adds WebDriver BiDi diagnostic event logging to the logging pipeline with a specified minimum event level.
    /// This enables WebDriverBiDi EventSource events to be captured by ILogger.
    /// </summary>
    /// <param name="builder">The <see cref="ILoggingBuilder"/> to add logging to.</param>
    /// <param name="minimumLevel">The minimum <see cref="EventLevel"/> to capture.</param>
    /// <returns>The <see cref="ILoggingBuilder"/> so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is null.</exception>
    /// <remarks>
    /// <para>
    /// This method registers a singleton <see cref="WebDriverBiDiEventSourceLogger"/> that listens
    /// to WebDriverBiDi diagnostic events and forwards them to the configured logging infrastructure.
    /// </para>
    /// <para>
    /// <strong>Event Level Mapping:</strong>
    /// </para>
    /// <list type="bullet">
    /// <item><description><see cref="EventLevel.LogAlways"/> → <see cref="LogLevel.Information"/>; as <paramref name="minimumLevel"/> it captures every event</description></item>
    /// <item><description><see cref="EventLevel.Verbose"/> → <see cref="LogLevel.Debug"/></description></item>
    /// <item><description><see cref="EventLevel.Informational"/> → <see cref="LogLevel.Information"/></description></item>
    /// <item><description><see cref="EventLevel.Warning"/> → <see cref="LogLevel.Warning"/></description></item>
    /// <item><description><see cref="EventLevel.Error"/> → <see cref="LogLevel.Error"/></description></item>
    /// <item><description><see cref="EventLevel.Critical"/> → <see cref="LogLevel.Critical"/></description></item>
    /// <item><description>any other value → <see cref="LogLevel.Trace"/></description></item>
    /// </list>
    /// <para>
    /// <strong>Example:</strong>
    /// </para>
    /// <code>
    /// services.AddLogging(builder =>
    /// {
    ///     builder.AddConsole();
    ///     builder.AddWebDriverBiDi(EventLevel.Verbose); // Raise verbose events as well...
    ///     builder.SetMinimumLevel(LogLevel.Debug);      // ...and let them through: they are logged at Debug
    /// });
    /// </code>
    /// <para>
    /// <paramref name="minimumLevel"/> decides which events are raised and forwarded; the logger's own level for
    /// the category then decides which of them are written, so an event mapped to a level the logger filters out
    /// is dropped there.
    /// </para>
    /// <para>
    /// <strong>Registered once (first call wins):</strong> the listener is registered with
    /// <c>TryAddSingleton</c>, capturing <paramref name="minimumLevel"/> in the registration. Only the
    /// first <c>AddWebDriverBiDi</c> call on a given service collection takes effect; a later call —
    /// including one that passes a different <paramref name="minimumLevel"/> — is silently ignored, and
    /// the level from the first call remains in effect. Call this method a single time, with the level
    /// you want.
    /// </para>
    /// </remarks>
    public static ILoggingBuilder AddWebDriverBiDi(this ILoggingBuilder builder, EventLevel minimumLevel)
    {
        if (builder == null)
        {
            throw new ArgumentNullException(nameof(builder));
        }

        // Register the EventSource listener as a singleton. The ILogger it forwards to is resolved
        // lazily so that constructing the listener does not resolve an ILogger from the ILoggerFactory
        // that is still being built when the activator below is constructed. PublicationOnly does not
        // remember a failure, so the next event tries again.
        builder.Services.TryAddSingleton(serviceProvider => new WebDriverBiDiEventSourceLogger(new Lazy<ILogger>(() => serviceProvider.GetRequiredService<ILogger<WebDriverBiDiEventSourceLogger>>(), LazyThreadSafetyMode.PublicationOnly), minimumLevel));

        // Register an ILoggerProvider whose only job is to force the listener singleton to be
        // constructed (and thereby subscribe to the EventSource) as soon as the logging pipeline is
        // built, without the application having to resolve WebDriverBiDiEventSourceLogger itself.
        // TryAddEnumerable keeps a single activator even if AddWebDriverBiDi is called more than once.
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, WebDriverBiDiLoggerActivator>());

        return builder;
    }
}
