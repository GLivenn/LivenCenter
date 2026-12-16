using System.Text.Json.Serialization;
using LivenCenter.SDK;

namespace LivenCenter.Core.Settings;

public enum AppThemeMode
{
    System = 0,
    Light = 1,
    Dark = 2,
    LiquidGlass = 3
}

public enum LiquidGlassTone
{
    Light = 0,
    Dark = 1
}

public sealed class StoredProxySettings
{
    public ProxyProtocol Protocol { get; set; } = ProxyProtocol.Off;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 10808;
    public string Username { get; set; } = string.Empty;
    public string ProtectedPassword { get; set; } = string.Empty;
}

public sealed class AppSettings
{
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;

    /// <summary>
    /// Active accent across Light, Dark, System, and Liquid Glass themes.
    /// Defaults to "prism" (soft near-pastel gradient).
    /// </summary>
    public string AccentId { get; set; } = "prism";

    /// <summary>
    /// Accent color saturation/intensity from 0.0 (calm muted neutral) to 1.0 (vivid full saturation).
    /// Defaults to 0.60 for comfortable, eye-friendly desktop contrast.
    /// </summary>
    public double AccentIntensity { get; set; } = 0.60;

    /// <summary>
    /// Light or Dark glass variant when ThemeMode == LiquidGlass.
    /// </summary>
    public LiquidGlassTone GlassTone { get; set; } = LiquidGlassTone.Dark;

    /// <summary>
    /// Unified Liquid Glass frost & optical intensity from 0.0 (crystal clear) to 1.0 (deep frosted peak).
    /// </summary>
    public double GlassDensity { get; set; } = 0.55;

    public string Language { get; set; } = "ru";
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public StoredProxySettings Proxy { get; set; } = new();
    public HashSet<string> DisabledModules { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Official GitHub raw URL for signed registry.json.
    /// </summary>
    public string RegistryUrl { get; set; } = "https://raw.githubusercontent.com/GLivenn/LivenCenter/main/registry/registry.json";

    [JsonIgnore]
    public const string DefaultAccentPrism = "prism";
}
