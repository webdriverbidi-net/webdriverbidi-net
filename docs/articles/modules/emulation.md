# Emulation Module

The Emulation module provides functionality for emulating device characteristics and media features in the browser.

## Overview

The Emulation module allows you to:
- Set user agent strings
- Override forced colors mode theme (light/dark)
- Override geolocation
- Emulate timezone and locale settings
- Override media features (e.g., `prefers-color-scheme`, `prefers-reduced-motion`)
- Emulate network conditions (e.g., offline)
- Override screen orientation (portrait/landscape)
- Override screen settings (dimensions)
- Override JavaScript enabled state
- Override scrollbar type (classic/overlay)
- Override text layout mode (mobile text autosizing)
- Override touch capability (max touch points)
- Override viewport meta tag handling

## Accessing the Module

[!code-csharp[Accessing Module](../../code/modules/EmulationModuleSamples.cs#AccessingModule)]

## Scoping

Every command in this module takes `BrowsingContextIds` and `UserContextIds` collections that limit the override to
particular browsing contexts or user contexts. Leaving both empty means "not specified", and the two groups
of commands treat that differently:

| Behavior when unscoped | Commands |
|---|---|
| Applies globally, becoming the default for new contexts | `setUserAgentOverride`, `setForcedColorsModeThemeOverride`, `setGeolocationOverride`, `setMediaFeaturesOverride`, `setNetworkConditions`, `setScrollbarTypeOverride`, `setTextLayoutModeOverride`, `setTouchOverride`, `setViewportMetaOverride` |
| **Rejected with `invalid argument`** | `setLocaleOverride`, `setTimezoneOverride`, `setScreenSettingsOverride`, `setScreenOrientationOverride`, `setScriptingEnabled` |

For the second group the specification requires a scope, so add at least one browsing context or user
context before executing the command. Do the same for `setGeolocationOverride`: at the time of writing, Chrome
and Firefox reject it without a scope, although the specification allows that.

The two scopes are mutually exclusive. A command that names both browsing contexts and user contexts is
rejected with `invalid argument`, so scope each command one way or the other. The same holds outside this
module wherever a command offers both, such as `browsingContext.setViewport` (whose `BrowsingContextId` and
`UserContextIds` cannot be combined), `browsingContext.setBypassCSP`, `network.setExtraHeaders` and
`script.addPreloadScript`.

## Browser Support

At the time of writing, Chrome supports every command in this module. Firefox does not support these, and answers
them with an `unknown command` error, which surfaces as a `WebDriverBiDiCommandException` whose `ErrorCode` is
`ErrorCode.UnknownCommand`:

- `setForcedColorsModeThemeOverride`
- `setScriptingEnabled`
- `setScrollbarTypeOverride`
- `setTextLayoutModeOverride`
- `setTouchOverride`
- `setViewportMetaOverride`

Both browsers support `setMediaFeaturesOverride` for some features only, and reject the others with
`ErrorCode.UnsupportedOperation`. Chrome accepts `color-gamut`, `forced-colors`, `prefers-color-scheme`,
`prefers-contrast`, `prefers-reduced-data`, `prefers-reduced-motion` and `prefers-reduced-transparency`. Firefox
accepts only `prefers-color-scheme`.

Firefox also rejects the [error form of the geolocation override](#simulate-a-position-error).

## Timeout and Cancellation

All commands in this module accept optional `timeoutOverride` and `CancellationToken` parameters. Use `timeoutOverride` to set a per-command timeout (defaults to `BiDiDriver.DefaultCommandTimeout` when omitted). Use `CancellationToken` for cooperative cancellation. See the [API Design Guide](../advanced/api-design.md#timeout-and-cancellation) for details and examples.

## Viewport Emulation

Viewport emulation (setting viewport dimensions and device pixel ratio) is provided by the **BrowsingContext** module, not the Emulation module. See the [Browsing Context Module](browsing-context.md#setting-viewport) guide for details and code examples.

## User Agent Override

### Set Custom User Agent

[!code-csharp[Set Custom User Agent](../../code/modules/EmulationModuleSamples.cs#SetCustomUserAgent)]

### Common User Agents

[!code-csharp[Common User Agents](../../code/modules/EmulationModuleSamples.cs#CommonUserAgents)]

### Clear User Agent Override

[!code-csharp[Clear User Agent Override](../../code/modules/EmulationModuleSamples.cs#ClearUserAgentOverride)]

## Forced Colors Mode Theme

The Emulation module provides `SetForcedColorsModeThemeOverrideAsync` to emulate forced colors mode (the `forced-colors` CSS media feature) with a light or dark theme. To emulate ordinary light or dark mode — the `prefers-color-scheme` media feature — use the [media features override](#media-features-override) instead.

### Emulate Forced Colors Mode

[!code-csharp[Emulate Forced Colors Mode](../../code/modules/EmulationModuleSamples.cs#EmulateForcedColorsMode)]

### Clear Forced Colors Override

[!code-csharp[Clear Forced Colors Override](../../code/modules/EmulationModuleSamples.cs#ClearForcedColorsOverride)]

## Geolocation Override

### Set Location

[!code-csharp[Set Geolocation](../../code/modules/EmulationModuleSamples.cs#SetGeolocation)]

### Common Locations

[!code-csharp[Common Locations](../../code/modules/EmulationModuleSamples.cs#CommonLocations)]

### Clear Geolocation Override

[!code-csharp[Clear Geolocation Override](../../code/modules/EmulationModuleSamples.cs#ClearGeolocationOverride)]

### Simulate a Position Error

To make the page's location requests fail as if the device could not determine its position, send the error form of the override, `SetGeolocationOverrideErrorCommandParameters`. Its `Error` is a `GeolocationPositionError`, whose `Type` is always `positionUnavailable`, the only error the specification defines. The page's `getCurrentPosition` and `watchPosition` calls then receive the `POSITION_UNAVAILABLE` error (code 2). At the time of writing, Firefox rejects this form with an `invalid argument` error:

[!code-csharp[Simulate Position Error](../../code/modules/EmulationModuleSamples.cs#SimulatePositionError)]

## Timezone Emulation

### Set Timezone

[!code-csharp[Set Timezone](../../code/modules/EmulationModuleSamples.cs#SetTimezone)]

### Common Timezones

[!code-csharp[Common Timezones](../../code/modules/EmulationModuleSamples.cs#CommonTimezones)]

### Clear Timezone Override

[!code-csharp[Clear Timezone Override](../../code/modules/EmulationModuleSamples.cs#ClearTimezoneOverride)]

## Locale Emulation

### Set Locale

[!code-csharp[Set Locale](../../code/modules/EmulationModuleSamples.cs#SetLocale)]

### Clear Locale Override

[!code-csharp[Clear Locale Override](../../code/modules/EmulationModuleSamples.cs#ClearLocaleOverride)]

## Network Conditions Emulation

The Emulation module provides `SetNetworkConditionsAsync` to emulate network conditions such as offline mode. This is useful for testing how your application behaves when the network is unavailable.

### Emulate Offline

[!code-csharp[Emulate Offline](../../code/modules/EmulationModuleSamples.cs#EmulateOffline)]

### Clear Network Conditions Override

[!code-csharp[Clear Network Conditions Override](../../code/modules/EmulationModuleSamples.cs#ClearNetworkConditionsOverride)]

## Screen Orientation Override

The Emulation module provides `SetScreenOrientationOverrideAsync` to emulate different screen orientations (portrait, landscape). This is useful for testing mobile device behavior.

### Set Portrait Orientation

[!code-csharp[Set Portrait Orientation](../../code/modules/EmulationModuleSamples.cs#SetPortraitOrientation)]

### Set Landscape Orientation

[!code-csharp[Set Landscape Orientation](../../code/modules/EmulationModuleSamples.cs#SetLandscapeOrientation)]

### Clear Screen Orientation Override

[!code-csharp[Clear Screen Orientation Override](../../code/modules/EmulationModuleSamples.cs#ClearScreenOrientationOverride)]

## Screen Settings Override

The Emulation module provides `SetScreenSettingsOverrideAsync` to emulate screen dimensions (width and height). This can be used to simulate different display sizes.

### Set Screen Dimensions

[!code-csharp[Set Screen Dimensions](../../code/modules/EmulationModuleSamples.cs#SetScreenDimensions)]

### Clear Screen Settings Override

[!code-csharp[Clear Screen Settings Override](../../code/modules/EmulationModuleSamples.cs#ClearScreenSettingsOverride)]

## JavaScript Override

The Emulation module provides `SetScriptingEnabledAsync` to disable JavaScript for specified contexts. Note that this is primarily useful for simulating the case where JavaScript is disabled; the browser typically has JavaScript enabled by default.

### Disable JavaScript

[!code-csharp[Disable JavaScript](../../code/modules/EmulationModuleSamples.cs#DisableJavaScript)]

### Clear Scripting Override

[!code-csharp[Clear Scripting Override](../../code/modules/EmulationModuleSamples.cs#ClearScriptingOverride)]

## Scrollbar Type Override

The Emulation module provides `SetScrollbarTypeOverrideAsync` to emulate different scrollbar types (classic or overlay). This is useful for testing how your application handles different scrollbar behaviors across platforms.

### Set Overlay Scrollbars

[!code-csharp[Set Overlay Scrollbars](../../code/modules/EmulationModuleSamples.cs#SetOverlayScrollbars)]

### Clear Scrollbar Type Override

[!code-csharp[Clear Scrollbar Type Override](../../code/modules/EmulationModuleSamples.cs#ClearScrollbarTypeOverride)]

## Text Layout Mode Override

The Emulation module provides `SetTextLayoutModeOverrideAsync` to emulate the text layout mode a mobile browser uses. The specification defines a single mode, `TextLayoutMode.Mobile`, which turns on text autosizing (also called font inflation): the browser enlarges blocks of text so they stay readable in a narrow viewport without the user zooming in. Pages usually control this behavior through the `text-size-adjust` CSS property, so the override is useful for testing how that property and your text sizing behave on mobile devices.

A browser that knows the command but cannot emulate the text layout mode rejects a `Mobile` override with an `unsupported operation` error, which surfaces as a `WebDriverBiDiCommandException` whose `ErrorCode` is `ErrorCode.UnsupportedOperation`. Clearing the override never raises that error, and returns the page to the browser's default text layout mode. A browser that does not know the command, such as Firefox at the time of writing, answers both with `unknown command` instead.

### Set Mobile Text Layout Mode

[!code-csharp[Set Mobile Text Layout Mode](../../code/modules/EmulationModuleSamples.cs#SetMobileTextLayoutMode)]

### Clear Text Layout Mode Override

[!code-csharp[Clear Text Layout Mode Override](../../code/modules/EmulationModuleSamples.cs#ClearTextLayoutModeOverride)]

## Touch Override

The Emulation module provides `SetTouchOverrideAsync` to emulate touch capability by setting the maximum number of touch points. This is useful for testing touch-enabled interfaces on devices that may not have native touch support.

### Enable Touch Emulation

[!code-csharp[Enable Touch Emulation](../../code/modules/EmulationModuleSamples.cs#EnableTouchEmulation)]

### Clear Touch Override

[!code-csharp[Clear Touch Override](../../code/modules/EmulationModuleSamples.cs#ClearTouchOverride)]

## Media Features Override

The Emulation module provides `SetMediaFeaturesOverrideAsync` to override CSS media features such as `prefers-color-scheme` and `prefers-reduced-motion`, allowing you to test styles and behavior that respond to media queries without changing operating system settings.

### Set Media Features

[!code-csharp[Set Media Features](../../code/modules/EmulationModuleSamples.cs#SetMediaFeatures)]

Each command replaces every media feature emulated at the scope it targets. To add reduced motion to a dark color scheme that is already in effect, send both features again.

### Clear Media Features Override

[!code-csharp[Clear Media Features Override](../../code/modules/EmulationModuleSamples.cs#ClearMediaFeaturesOverride)]

## Viewport Meta Override

The Emulation module provides `SetViewportMetaOverrideAsync` to override how the browser honors the page's `<meta name="viewport">` tag, which is useful when testing mobile layouts.

### Set Viewport Meta Override

[!code-csharp[Set Viewport Meta Override](../../code/modules/EmulationModuleSamples.cs#SetViewportMetaOverride)]

### Clear Viewport Meta Override

[!code-csharp[Clear Viewport Meta Override](../../code/modules/EmulationModuleSamples.cs#ClearViewportMetaOverride)]

## Common Patterns

### Pattern: Mobile Device Emulation

[!code-csharp[Mobile Device Emulation](../../code/modules/EmulationModuleSamples.cs#MobileDeviceEmulation)]

[!code-csharp[Mobile Device Emulation](../../code/modules/EmulationModuleSamples.cs#MobileDeviceEmulationUsage)]


### Pattern: Responsive Testing

[!code-csharp[Responsive Testing](../../code/modules/EmulationModuleSamples.cs#ResponsiveTesting)]

### Pattern: Dark Mode Testing

[!code-csharp[Dark Mode Testing](../../code/modules/EmulationModuleSamples.cs#DarkModeTesting)]

### Pattern: Location-Based Testing

[!code-csharp[Location-Based Testing](../../code/modules/EmulationModuleSamples.cs#Location-BasedTesting)]

## Best Practices

1. **Reset between tests**: Clear emulation settings between test cases
2. **Match device characteristics**: Set viewport, user agent, and pixel ratio together
3. **Test real devices**: Emulation is useful but test on real devices when possible
4. **Verify settings**: Check that emulation applied correctly
5. **Consider performance**: Some emulations may affect performance

## Limitations

- Emulation is not perfect - some device-specific behaviors may not be replicated
- Hardware features (camera, sensors) cannot be fully emulated
- Performance characteristics differ from real devices
- Some browser features may detect emulation

## Common Issues

### Viewport Not Changing

**Problem**: Viewport size doesn't change after setting.

**Solution**:
- Ensure the browsing context is valid
- Try refreshing the page after setting viewport
- Check that the page doesn't override viewport settings

### User Agent Not Applied

**Problem**: Websites detect wrong device despite user agent override.

**Solution**:
- Set user agent before navigation
- Also set viewport and device pixel ratio
- Some sites use other detection methods (touch events, etc.)

### Geolocation Permission Denied

**Problem**: Page can't access geolocation even after setting.

**Solution**:
- Grant geolocation permission through browser settings
- Use the Permissions module to grant access
- Check browser console for permission errors

## Next Steps

- [Browser Module](browser.md): Browser-level operations
- [Browsing Context Module](browsing-context.md): Viewport and navigation
- [Additional Modules](additional-modules.md): Other specialized modules
- [API Reference](../../api/index.md): Complete API documentation
