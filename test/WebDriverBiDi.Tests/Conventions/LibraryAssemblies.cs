namespace WebDriverBiDi.Conventions;

using System.Reflection;

/// <summary>
/// The assemblies whose protocol types the convention tests check: the library, and the packages that add the
/// browser-specific parts of the protocol.
/// </summary>
internal static class LibraryAssemblies
{
    /// <summary>
    /// Gets the assemblies.
    /// </summary>
    public static IReadOnlyList<Assembly> All { get; } =
    [
        typeof(BiDiDriver).Assembly,
        typeof(Chromium.Cdp.CdpModule).Assembly,
        typeof(Firefox.Debugging.DebuggingModule).Assembly,
    ];

    /// <summary>
    /// Gets the types that the assemblies declare.
    /// </summary>
    public static IReadOnlyList<Type> Types { get; } = [.. All.SelectMany(assembly => assembly.GetTypes())];

    /// <summary>
    /// Creates one of each module that a driver does not create itself, registered with the driver.
    /// </summary>
    /// <param name="driver">The driver.</param>
    /// <returns>The modules.</returns>
    public static IReadOnlyList<WebDriverBiDi.Module> CreateBrowserSpecificModules(BiDiDriver driver)
    {
        return
        [
            new Chromium.BrowsingContext.ChromiumBrowsingContextModule(driver),
            new Chromium.Cdp.CdpModule(driver),
            new Firefox.Debugging.DebuggingModule(driver),
            new Firefox.Profiler.ProfilerModule(driver),
            new Firefox.WebExtension.FirefoxWebExtensionModule(driver),
        ];
    }

    /// <summary>
    /// Determines whether one of the assemblies declares a type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if one of the assemblies declares the type.</returns>
    public static bool Declare(Type type) => All.Contains(type.Assembly);
}
