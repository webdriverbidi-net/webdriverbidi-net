// <copyright file="EmulationModuleSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/modules/emulation.md

#pragma warning disable CS0219

namespace WebDriverBiDi.Docs.Code.Modules;

using System.Collections.Generic;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Emulation;
using WebDriverBiDi.Permissions;
using WebDriverBiDi.Script;

/// <summary>
/// Snippets for Emulation module documentation. Compiled at build time to prevent API drift.
/// </summary>
public class EmulationModuleSamples
{
    /// <summary>
    /// Accessing the module.
    /// </summary>
    public static void AccessingModule(BiDiDriver driver)
    {
        #region AccessingModule
        EmulationModule emulation = driver.Emulation;
        #endregion
    }

    /// <summary>
    /// Set custom user agent.
    /// </summary>
    public static async Task SetCustomUserAgent(BiDiDriver driver, string contextId)
    {
        #region SetCustomUserAgent
        SetUserAgentOverrideCommandParameters parameters = new SetUserAgentOverrideCommandParameters
        {
            UserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 15_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/15.0 Mobile/15E148 Safari/604.1",
            BrowsingContextIds = { contextId }
        };

        await driver.Emulation.SetUserAgentOverrideAsync(parameters);
        Console.WriteLine("User agent set to iPhone");
        #endregion
    }

    /// <summary>
    /// Common user agents.
    /// </summary>
    public static async Task CommonUserAgents(BiDiDriver driver, string contextId)
    {
        #region CommonUserAgents
        // Mobile Safari (iPhone)
        string iPhoneUA = "Mozilla/5.0 (iPhone; CPU iPhone OS 15_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/15.0 Mobile/15E148 Safari/604.1";

        // Mobile Chrome (Android)
        string androidUA = "Mozilla/5.0 (Linux; Android 12; Pixel 6) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/96.0.4664.45 Mobile Safari/537.36";

        // Desktop Safari (macOS)
        string safariUA = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/15.0 Safari/605.1.15";

        // Desktop Firefox
        string firefoxUA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:95.0) Gecko/20100101 Firefox/95.0";

        await driver.Emulation.SetUserAgentOverrideAsync(
            new SetUserAgentOverrideCommandParameters
            {
                UserAgent = iPhoneUA,
                BrowsingContextIds = { contextId }
            });
        #endregion
    }

    /// <summary>
    /// Clear user agent override.
    /// </summary>
    public static async Task ClearUserAgentOverride(BiDiDriver driver, string contextId)
    {
        #region ClearUserAgentOverride
        SetUserAgentOverrideCommandParameters parameters =
            SetUserAgentOverrideCommandParameters.ResetUserAgentOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetUserAgentOverrideAsync(parameters);
        Console.WriteLine("User agent override cleared");
        #endregion
    }

    /// <summary>
    /// Emulate forced colors mode with a dark theme.
    /// </summary>
    public static async Task EmulateForcedColorsMode(BiDiDriver driver, string contextId)
    {
        #region EmulateForcedColorsMode
        SetForcedColorsModeThemeOverrideCommandParameters parameters =
            new SetForcedColorsModeThemeOverrideCommandParameters
            {
                Theme = ForcedColorsModeTheme.Dark,
                BrowsingContextIds = { contextId }
            };

        await driver.Emulation.SetForcedColorsModeThemeOverrideAsync(parameters);
        Console.WriteLine("Forced colors mode enabled with a dark theme");

        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                "window.matchMedia('(forced-colors: active)').matches",
                new ContextTarget(contextId),
                true));

        if (result is EvaluateResultSuccess success)
        {
            bool isForcedColors = success.Result.As<BooleanRemoteValue>().Value;
            Console.WriteLine($"Forced colors active: {isForcedColors}");
        }
        #endregion
    }

    /// <summary>
    /// Clear forced colors theme override.
    /// </summary>
    public static async Task ClearForcedColorsOverride(BiDiDriver driver, string contextId)
    {
        #region ClearForcedColorsOverride
        // Use reset property of command parameters to clear the override
        SetForcedColorsModeThemeOverrideCommandParameters parameters =
            SetForcedColorsModeThemeOverrideCommandParameters.ResetForcedColorsModeThemeOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetForcedColorsModeThemeOverrideAsync(parameters);
        Console.WriteLine("Forced colors override cleared");
        #endregion
    }

    /// <summary>
    /// Set geolocation.
    /// </summary>
    public static async Task SetGeolocation(BiDiDriver driver, string contextId)
    {
        #region SetGeolocation
        // A page can read its location only with permission; without it, the browser may wait for a user to answer
        await driver.Permissions.SetPermissionAsync(
            new SetPermissionCommandParameters(
                new PermissionDescriptor("geolocation"),
                PermissionState.Granted,
                "https://example.com"));

        SetGeolocationOverrideCoordinatesCommandParameters parameters =
            new SetGeolocationOverrideCoordinatesCommandParameters
            {
                Coordinates = new GeolocationCoordinates(37.7749, -122.4194) { Accuracy = 100 },
                BrowsingContextIds = { contextId }
            };

        await driver.Emulation.SetGeolocationOverrideAsync(parameters);
        Console.WriteLine("Geolocation set to San Francisco");

        // Verify location in a page of https://example.com
        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                @"new Promise((resolve, reject) => {
                    navigator.geolocation.getCurrentPosition(
                        (pos) => resolve({
                            lat: pos.coords.latitude,
                            lng: pos.coords.longitude
                        }),
                        (err) => reject(new Error(err.message))
                    );
                })",
                new ContextTarget(contextId),
                true));

        if (result is EvaluateResultSuccess success &&
            success.Result.As<KeyValuePairCollectionRemoteValue>().Value is RemoteValueDictionary location)
        {
            Console.WriteLine($"Browser location: {location["lat"].As<NumberRemoteValue>().Value}, {location["lng"].As<NumberRemoteValue>().Value}");
        }
        #endregion
    }

    /// <summary>
    /// Common geolocation locations.
    /// </summary>
    public static async Task CommonLocations(BiDiDriver driver, string contextId)
    {
        #region CommonLocations
        // New York
        await driver.Emulation.SetGeolocationOverrideAsync(
            new SetGeolocationOverrideCoordinatesCommandParameters
            {
                Coordinates = new GeolocationCoordinates(40.7128, -74.0060) { Accuracy = 100 },
                BrowsingContextIds = { contextId }
            });

        // London
        await driver.Emulation.SetGeolocationOverrideAsync(
            new SetGeolocationOverrideCoordinatesCommandParameters
            {
                Coordinates = new GeolocationCoordinates(51.5074, -0.1278) { Accuracy = 100 },
                BrowsingContextIds = { contextId }
            });

        // Tokyo
        await driver.Emulation.SetGeolocationOverrideAsync(
            new SetGeolocationOverrideCoordinatesCommandParameters
            {
                Coordinates = new GeolocationCoordinates(35.6762, 139.6503) { Accuracy = 100 },
                BrowsingContextIds = { contextId }
            });
        #endregion
    }

    /// <summary>
    /// Clear geolocation override.
    /// </summary>
    public static async Task ClearGeolocationOverride(BiDiDriver driver, string contextId)
    {
        #region ClearGeolocationOverride
        SetGeolocationOverrideCommandParameters parameters =
            SetGeolocationOverrideCommandParameters.ResetGeolocationOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetGeolocationOverrideAsync(parameters);
        Console.WriteLine("Geolocation override cleared");
        #endregion
    }

    /// <summary>
    /// Simulate a geolocation position error.
    /// </summary>
    public static async Task SimulatePositionError(BiDiDriver driver, string contextId)
    {
        #region SimulatePositionError
        // Without permission, the page would fail with PERMISSION_DENIED, or wait for a user to answer
        await driver.Permissions.SetPermissionAsync(
            new SetPermissionCommandParameters(
                new PermissionDescriptor("geolocation"),
                PermissionState.Granted,
                "https://example.com"));

        SetGeolocationOverrideErrorCommandParameters parameters = new SetGeolocationOverrideErrorCommandParameters();
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetGeolocationOverrideAsync(parameters);

        // A location request from a page of https://example.com now fails with POSITION_UNAVAILABLE.
        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                @"new Promise((resolve) => {
                    navigator.geolocation.getCurrentPosition(
                        () => resolve('position received'),
                        (error) => resolve('error code ' + error.code)
                    );
                })",
                new ContextTarget(contextId),
                true));

        if (result is EvaluateResultSuccess success)
        {
            Console.WriteLine(success.Result.As<StringRemoteValue>().Value); // "error code 2"
        }
        #endregion
    }

    /// <summary>
    /// Set timezone.
    /// </summary>
    public static async Task SetTimezone(BiDiDriver driver, string contextId)
    {
        #region SetTimezone
        SetTimeZoneOverrideCommandParameters parameters = new SetTimeZoneOverrideCommandParameters
        {
            TimeZone = "America/Los_Angeles",
            BrowsingContextIds = { contextId }
        };

        await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
        Console.WriteLine("Timezone set to Pacific Time");

        // Verify timezone
        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                "Intl.DateTimeFormat().resolvedOptions().timeZone",
                new ContextTarget(contextId),
                true));

        if (result is EvaluateResultSuccess success)
        {
            string timezone = success.Result.As<StringRemoteValue>().Value;
            Console.WriteLine($"Browser timezone: {timezone}");
        }
        #endregion
    }

    /// <summary>
    /// Common timezones.
    /// </summary>
    public static async Task CommonTimezones(BiDiDriver driver, string contextId)
    {
        #region CommonTimezones
        // Pacific Time (US West Coast)
        await driver.Emulation.SetTimeZoneOverrideAsync(
            new SetTimeZoneOverrideCommandParameters
            {
                TimeZone = "America/Los_Angeles",
                BrowsingContextIds = { contextId }
            });

        // Eastern Time (US East Coast)
        await driver.Emulation.SetTimeZoneOverrideAsync(
            new SetTimeZoneOverrideCommandParameters
            {
                TimeZone = "America/New_York",
                BrowsingContextIds = { contextId }
            });

        // UTC
        await driver.Emulation.SetTimeZoneOverrideAsync(
            new SetTimeZoneOverrideCommandParameters
            {
                TimeZone = "UTC",
                BrowsingContextIds = { contextId }
            });

        // Tokyo
        await driver.Emulation.SetTimeZoneOverrideAsync(
            new SetTimeZoneOverrideCommandParameters
            {
                TimeZone = "Asia/Tokyo",
                BrowsingContextIds = { contextId }
            });
        #endregion
    }

    /// <summary>
    /// Clear timezone override.
    /// </summary>
    public static async Task ClearTimezoneOverride(BiDiDriver driver, string contextId)
    {
        #region ClearTimezoneOverride
        SetTimeZoneOverrideCommandParameters parameters =
            SetTimeZoneOverrideCommandParameters.ResetTimeZoneOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetTimeZoneOverrideAsync(parameters);
        Console.WriteLine("Timezone override cleared");
        #endregion
    }

    /// <summary>
    /// Set locale.
    /// </summary>
    public static async Task SetLocale(BiDiDriver driver, string contextId)
    {
        #region SetLocale
        SetLocaleOverrideCommandParameters parameters = new SetLocaleOverrideCommandParameters
        {
            Locale = "fr-FR",
            BrowsingContextIds = { contextId }
        };

        await driver.Emulation.SetLocaleOverrideAsync(parameters);
        Console.WriteLine("Locale set to French");

        // Verify locale
        EvaluateResult result = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                "navigator.language",
                new ContextTarget(contextId),
                true));

        if (result is EvaluateResultSuccess success)
        {
            string locale = success.Result.As<StringRemoteValue>().Value;
            Console.WriteLine($"Browser locale: {locale}");
        }
        #endregion
    }

    /// <summary>
    /// Clear locale override.
    /// </summary>
    public static async Task ClearLocaleOverride(BiDiDriver driver, string contextId)
    {
        #region ClearLocaleOverride
        SetLocaleOverrideCommandParameters parameters =
            SetLocaleOverrideCommandParameters.ResetLocaleOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetLocaleOverrideAsync(parameters);
        Console.WriteLine("Locale override cleared");
        #endregion
    }

    /// <summary>
    /// Emulate offline network conditions.
    /// </summary>
    public static async Task EmulateOffline(BiDiDriver driver, string contextId)
    {
        #region EmulateOffline
        SetNetworkConditionsCommandParameters parameters = new SetNetworkConditionsCommandParameters
        {
            NetworkConditions = new NetworkConditionsOffline(),
            BrowsingContextIds = { contextId }
        };

        await driver.Emulation.SetNetworkConditionsAsync(parameters);
        Console.WriteLine("Network set to offline");
        #endregion
    }

    /// <summary>
    /// Clear network conditions override.
    /// </summary>
    public static async Task ClearNetworkConditionsOverride(BiDiDriver driver, string contextId)
    {
        #region ClearNetworkConditionsOverride
        SetNetworkConditionsCommandParameters parameters =
            SetNetworkConditionsCommandParameters.ResetNetworkConditions;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetNetworkConditionsAsync(parameters);
        Console.WriteLine("Network conditions override cleared");
        #endregion
    }

    /// <summary>
    /// Set portrait screen orientation.
    /// </summary>
    public static async Task SetPortraitOrientation(BiDiDriver driver, string contextId)
    {
        #region SetPortraitOrientation
        SetScreenOrientationOverrideCommandParameters parameters =
            new SetScreenOrientationOverrideCommandParameters
            {
                ScreenOrientation = new ScreenOrientation(
                    ScreenOrientationNatural.Portrait,
                    ScreenOrientationType.PortraitPrimary),
                BrowsingContextIds = { contextId }
            };

        await driver.Emulation.SetScreenOrientationOverrideAsync(parameters);
        Console.WriteLine("Screen orientation set to portrait");
        #endregion
    }

    /// <summary>
    /// Set landscape screen orientation.
    /// </summary>
    public static async Task SetLandscapeOrientation(BiDiDriver driver, string contextId)
    {
        #region SetLandscapeOrientation
        SetScreenOrientationOverrideCommandParameters parameters =
            new SetScreenOrientationOverrideCommandParameters
            {
                ScreenOrientation = new ScreenOrientation(
                    ScreenOrientationNatural.Landscape,
                    ScreenOrientationType.LandscapePrimary),
                BrowsingContextIds = { contextId }
            };

        await driver.Emulation.SetScreenOrientationOverrideAsync(parameters);
        Console.WriteLine("Screen orientation set to landscape");
        #endregion
    }

    /// <summary>
    /// Clear screen orientation override.
    /// </summary>
    public static async Task ClearScreenOrientationOverride(BiDiDriver driver, string contextId)
    {
        #region ClearScreenOrientationOverride
        SetScreenOrientationOverrideCommandParameters parameters =
            SetScreenOrientationOverrideCommandParameters.ResetScreenOrientationOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetScreenOrientationOverrideAsync(parameters);
        Console.WriteLine("Screen orientation override cleared");
        #endregion
    }

    /// <summary>
    /// Set screen dimensions.
    /// </summary>
    public static async Task SetScreenDimensions(BiDiDriver driver, string contextId)
    {
        #region SetScreenDimensions
        SetScreenSettingsOverrideCommandParameters parameters =
            new SetScreenSettingsOverrideCommandParameters
            {
                ScreenArea = new ScreenArea(1920, 1080),
                BrowsingContextIds = { contextId }
            };

        await driver.Emulation.SetScreenSettingsOverrideAsync(parameters);
        Console.WriteLine("Screen dimensions set to 1920x1080");
        #endregion
    }

    /// <summary>
    /// Clear screen settings override.
    /// </summary>
    public static async Task ClearScreenSettingsOverride(BiDiDriver driver, string contextId)
    {
        #region ClearScreenSettingsOverride
        SetScreenSettingsOverrideCommandParameters parameters =
            SetScreenSettingsOverrideCommandParameters.ResetScreenSettingsOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetScreenSettingsOverrideAsync(parameters);
        Console.WriteLine("Screen settings override cleared");
        #endregion
    }

    /// <summary>
    /// Disable JavaScript for a context.
    /// </summary>
    public static async Task DisableJavaScript(BiDiDriver driver, string contextId)
    {
        #region DisableJavaScript
        SetScriptingEnabledCommandParameters parameters = new SetScriptingEnabledCommandParameters
        {
            IsScriptingEnabled = false,
            BrowsingContextIds = { contextId }
        };

        await driver.Emulation.SetScriptingEnabledAsync(parameters);
        Console.WriteLine("JavaScript disabled");
        #endregion
    }

    /// <summary>
    /// Clear scripting override.
    /// </summary>
    public static async Task ClearScriptingOverride(BiDiDriver driver, string contextId)
    {
        #region ClearScriptingOverride
        SetScriptingEnabledCommandParameters parameters =
            SetScriptingEnabledCommandParameters.ResetScriptingEnabled;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetScriptingEnabledAsync(parameters);
        Console.WriteLine("Scripting override cleared");
        #endregion
    }

    /// <summary>
    /// Set overlay scrollbars.
    /// </summary>
    public static async Task SetOverlayScrollbars(BiDiDriver driver, string contextId)
    {
        #region SetOverlayScrollbars
        SetScrollbarTypeOverrideCommandParameters parameters =
            new SetScrollbarTypeOverrideCommandParameters
            {
                ScrollbarType = ScrollbarType.Overlay,
                BrowsingContextIds = { contextId }
            };

        await driver.Emulation.SetScrollbarTypeOverrideAsync(parameters);
        Console.WriteLine("Scrollbar type set to overlay");
        #endregion
    }

    /// <summary>
    /// Clear scrollbar type override.
    /// </summary>
    public static async Task ClearScrollbarTypeOverride(BiDiDriver driver, string contextId)
    {
        #region ClearScrollbarTypeOverride
        SetScrollbarTypeOverrideCommandParameters parameters =
            SetScrollbarTypeOverrideCommandParameters.ResetScrollbarTypeOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetScrollbarTypeOverrideAsync(parameters);
        Console.WriteLine("Scrollbar type override cleared");
        #endregion
    }

    /// <summary>
    /// Set mobile text layout mode.
    /// </summary>
    public static async Task SetMobileTextLayoutMode(BiDiDriver driver, string contextId)
    {
        #region SetMobileTextLayoutMode
        SetTextLayoutModeOverrideCommandParameters parameters =
            new SetTextLayoutModeOverrideCommandParameters()
            {
                TextLayoutMode = TextLayoutMode.Mobile,
                BrowsingContextIds = { contextId }
            };

        await driver.Emulation.SetTextLayoutModeOverrideAsync(parameters);
        Console.WriteLine("Text layout mode set to mobile");
        #endregion
    }

    /// <summary>
    /// Clear text layout mode override.
    /// </summary>
    public static async Task ClearTextLayoutModeOverride(BiDiDriver driver, string contextId)
    {
        #region ClearTextLayoutModeOverride
        SetTextLayoutModeOverrideCommandParameters parameters =
            SetTextLayoutModeOverrideCommandParameters.ResetTextLayoutModeOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetTextLayoutModeOverrideAsync(parameters);
        Console.WriteLine("Text layout mode override cleared");
        #endregion
    }

    /// <summary>
    /// Enable touch emulation with multiple touch points.
    /// </summary>
    public static async Task EnableTouchEmulation(BiDiDriver driver, string contextId)
    {
        #region EnableTouchEmulation
        SetTouchOverrideCommandParameters parameters = new SetTouchOverrideCommandParameters
        {
            MaxTouchPoints = 5,
            BrowsingContextIds = { contextId }
        };

        await driver.Emulation.SetTouchOverrideAsync(parameters);
        Console.WriteLine("Touch emulation enabled with 5 touch points");
        #endregion
    }

    /// <summary>
    /// Clear touch override.
    /// </summary>
    public static async Task ClearTouchOverride(BiDiDriver driver, string contextId)
    {
        #region ClearTouchOverride
        SetTouchOverrideCommandParameters parameters =
            SetTouchOverrideCommandParameters.ResetTouchOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetTouchOverrideAsync(parameters);
        Console.WriteLine("Touch override cleared");
        #endregion
    }

    /// <summary>
    /// Set media features override.
    /// </summary>
    public static async Task SetMediaFeatures(BiDiDriver driver, string contextId)
    {
        #region SetMediaFeatures
        SetMediaFeaturesOverrideCommandParameters parameters = new SetMediaFeaturesOverrideCommandParameters
        {
            Features = new MediaFeatures
            {
                PrefersColorScheme = PrefersColorSchemeMediaFeatureValue.Dark,
                PrefersReducedMotion = PrefersReducedMotionMediaFeatureValue.Reduce
            },
            BrowsingContextIds = { contextId }
        };

        await driver.Emulation.SetMediaFeaturesOverrideAsync(parameters);
        Console.WriteLine("Media features overridden: dark color scheme, reduced motion");
        #endregion
    }

    /// <summary>
    /// Clear media features override.
    /// </summary>
    public static async Task ClearMediaFeaturesOverride(BiDiDriver driver, string contextId)
    {
        #region ClearMediaFeaturesOverride
        SetMediaFeaturesOverrideCommandParameters parameters =
            SetMediaFeaturesOverrideCommandParameters.ResetMediaFeaturesOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetMediaFeaturesOverrideAsync(parameters);
        Console.WriteLine("Media features override cleared");
        #endregion
    }

    /// <summary>
    /// Set viewport meta override.
    /// </summary>
    public static async Task SetViewportMetaOverride(BiDiDriver driver, string contextId)
    {
        #region SetViewportMetaOverride
        SetViewportMetaOverrideCommandParameters parameters = new SetViewportMetaOverrideCommandParameters
        {
            IsViewportMetaOverridden = true,
            BrowsingContextIds = { contextId }
        };

        await driver.Emulation.SetViewportMetaOverrideAsync(parameters);
        Console.WriteLine("Viewport meta override enabled");
        #endregion
    }

    /// <summary>
    /// Clear viewport meta override.
    /// </summary>
    public static async Task ClearViewportMetaOverride(BiDiDriver driver, string contextId)
    {
        #region ClearViewportMetaOverride
        SetViewportMetaOverrideCommandParameters parameters =
            SetViewportMetaOverrideCommandParameters.ResetViewportMetaOverride;
        parameters.BrowsingContextIds.Add(contextId);

        await driver.Emulation.SetViewportMetaOverrideAsync(parameters);
        Console.WriteLine("Viewport meta override cleared");
        #endregion
    }

    /// <summary>
    /// Pattern: Mobile device emulation.
    /// </summary>
#region MobileDeviceEmulation
    public async Task EmulateMobileDevice(
        BiDiDriver driver,
        string contextId,
        string deviceName)
    {
        switch (deviceName.ToLower())
        {
            case "iphone":
                await driver.BrowsingContext.SetViewportAsync(
                    new SetViewportCommandParameters
                    {
                        BrowsingContextId = contextId,
                        Viewport = new Viewport(390, 844),
                        DevicePixelRatio = 3.0
                    });

                await driver.Emulation.SetUserAgentOverrideAsync(
                    new SetUserAgentOverrideCommandParameters
                    {
                        UserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 15_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/15.0 Mobile/15E148 Safari/604.1",
                        BrowsingContextIds = { contextId }
                    });
                break;

            case "android":
                await driver.BrowsingContext.SetViewportAsync(
                    new SetViewportCommandParameters
                    {
                        BrowsingContextId = contextId,
                        Viewport = new Viewport(412, 915),
                        DevicePixelRatio = 2.625
                    });

                await driver.Emulation.SetUserAgentOverrideAsync(
                    new SetUserAgentOverrideCommandParameters
                    {
                        UserAgent = "Mozilla/5.0 (Linux; Android 12; Pixel 6) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/96.0.4664.45 Mobile Safari/537.36",
                        BrowsingContextIds = { contextId }
                    });
                break;

            case "tablet":
                await driver.BrowsingContext.SetViewportAsync(
                    new SetViewportCommandParameters
                    {
                        BrowsingContextId = contextId,
                        Viewport = new Viewport(1024, 1366),
                        DevicePixelRatio = 2.0
                    });
                break;
        }

        Console.WriteLine($"Emulating {deviceName}");
    }
    #endregion

    public async Task EmulateMobileDeviceUsage(BiDiDriver driver, string contextId)
    {
        #region MobileDeviceEmulationUsage
        // Usage
        await EmulateMobileDevice(driver, contextId, "iphone");
        #endregion
    }

    /// <summary>
    /// Pattern: Responsive testing at multiple viewport sizes.
    /// </summary>
    public static async Task ResponsiveTesting(BiDiDriver driver, string contextId)
    {
        #region ResponsiveTesting
        // Test at multiple viewport sizes
        Dictionary<string, Viewport> viewports = new()
        {
            { "Mobile Small", new Viewport(320, 568) },
            { "Mobile Medium", new Viewport(375, 667) },
            { "Mobile Large", new Viewport(414, 896) },
            { "Tablet", new Viewport(768, 1024) },
            { "Desktop", new Viewport(1920, 1080) }
        };

        foreach (KeyValuePair<string, Viewport> viewport in viewports)
        {
            Console.WriteLine($"\nTesting {viewport.Key} ({viewport.Value.Width}x{viewport.Value.Height})");

            await driver.BrowsingContext.SetViewportAsync(
                new SetViewportCommandParameters
                {
                    BrowsingContextId = contextId,
                    Viewport = viewport.Value,
                    DevicePixelRatio = 1.0
                });

            // Take screenshot
            CaptureScreenshotCommandResult screenshot =
                await driver.BrowsingContext.CaptureScreenshotAsync(
                    new CaptureScreenshotCommandParameters(contextId));

            byte[] imageBytes = Convert.FromBase64String(screenshot.Data);
            await File.WriteAllBytesAsync(
                $"screenshot-{viewport.Key.Replace(" ", "-")}.png",
                imageBytes);
        }
        #endregion
    }

    /// <summary>
    /// Pattern: Dark mode testing.
    /// </summary>
    public static async Task DarkModeTesting(BiDiDriver driver, string contextId)
    {
        #region DarkModeTesting
        // Test both light and dark modes by overriding the prefers-color-scheme
        // CSS media feature.
        string[] colorSchemes = { "light", "dark" };

        foreach (string scheme in colorSchemes)
        {
            Console.WriteLine($"\nTesting {scheme} mode");

            PrefersColorSchemeMediaFeatureValue colorScheme = scheme == "dark" ? PrefersColorSchemeMediaFeatureValue.Dark : PrefersColorSchemeMediaFeatureValue.Light;
            await driver.Emulation.SetMediaFeaturesOverrideAsync(
                new SetMediaFeaturesOverrideCommandParameters
                {
                    Features = new MediaFeatures
                    {
                        PrefersColorScheme = colorScheme
                    },
                    BrowsingContextIds = { contextId }
                });

            // Navigate to page
            await driver.BrowsingContext.NavigateAsync(
                new NavigateCommandParameters(contextId, "https://example.com")
                { Wait = ReadinessState.Complete });

            // Verify color scheme applied
            EvaluateResult result = await driver.Script.EvaluateAsync(
                new EvaluateCommandParameters(
                    "getComputedStyle(document.body).backgroundColor",
                    new ContextTarget(contextId),
                    true));

            if (result is EvaluateResultSuccess success)
            {
                string bgColor = success.Result.As<StringRemoteValue>().Value;
                Console.WriteLine($"Background color: {bgColor}");
            }

            // Take screenshot
            CaptureScreenshotCommandResult screenshot =
                await driver.BrowsingContext.CaptureScreenshotAsync(
                    new CaptureScreenshotCommandParameters(contextId));

            byte[] imageBytes = Convert.FromBase64String(screenshot.Data);
            await File.WriteAllBytesAsync($"screenshot-{scheme}.png", imageBytes);
        }
        #endregion
    }

    /// <summary>
    /// Pattern: Location-based testing.
    /// </summary>
    public static async Task LocationBasedTesting(BiDiDriver driver, string contextId)
    {
        #region Location-BasedTesting
        // Let the page read its location without asking the user
        await driver.Permissions.SetPermissionAsync(
            new SetPermissionCommandParameters(
                new PermissionDescriptor("geolocation"),
                PermissionState.Granted,
                "https://example.com"));

        // Test application behavior in different locations
        Dictionary<string, GeolocationCoordinates> locations = new()
        {
            { "New York", new GeolocationCoordinates(40.7128, -74.0060) { Accuracy = 100 } },
            { "London", new GeolocationCoordinates(51.5074, -0.1278) { Accuracy = 100 } },
            { "Tokyo", new GeolocationCoordinates(35.6762, 139.6503) { Accuracy = 100 } },
            { "Sydney", new GeolocationCoordinates(-33.8688, 151.2093) { Accuracy = 100 } }
        };

        foreach (KeyValuePair<string, GeolocationCoordinates> location in locations)
        {
            Console.WriteLine($"\nTesting from {location.Key}");

            await driver.Emulation.SetGeolocationOverrideAsync(
                new SetGeolocationOverrideCoordinatesCommandParameters
                {
                    Coordinates = location.Value,
                    BrowsingContextIds = { contextId }
                });

            // Navigate to location-aware page
            await driver.BrowsingContext.NavigateAsync(
                new NavigateCommandParameters(contextId, "https://example.com/location")
                { Wait = ReadinessState.Complete });

            // Check location detection
            EvaluateResult result = await driver.Script.EvaluateAsync(
                new EvaluateCommandParameters(
                    "document.querySelector('#detected-location')?.textContent",
                    new ContextTarget(contextId),
                    true));

            // The result is a string only when the element exists
            if (result is EvaluateResultSuccess success &&
                success.Result is StringRemoteValue detectedLocation)
            {
                Console.WriteLine($"Detected: {detectedLocation.Value}");
            }
        }
        #endregion
    }
}
