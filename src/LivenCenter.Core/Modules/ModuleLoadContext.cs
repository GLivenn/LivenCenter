using System.Reflection;
using System.Runtime.Loader;

namespace LivenCenter.Core.Modules;

/// <summary>
/// Isolated, collectible AssemblyLoadContext for dynamically loading/unloading LivenCenter module DLLs.
/// Shared host contracts (LivenCenter.SDK, Avalonia.*) resolve from the default context so UI types match seamlessly.
/// </summary>
public sealed class ModuleLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    private static readonly string[] SharedPrefixes =
    {
        "LivenCenter.SDK",
        "Avalonia",
        "SkiaSharp",
        "HarfBuzzSharp",
        "MicroCom",
        "System.Reactive"
    };

    public ModuleLoadContext(string pluginMainAssemblyPath)
        : base(name: $"LivenModule:{Path.GetFileNameWithoutExtension(pluginMainAssemblyPath)}", isCollectible: true)
    {
        _resolver = new AssemblyDependencyResolver(pluginMainAssemblyPath);
    }

    public Assembly LoadAssemblyFromBytes(string dllPath)
    {
        var fullPath = Path.GetFullPath(dllPath);
        var assemblyBytes = File.ReadAllBytes(fullPath);
        using var asmStream = new MemoryStream(assemblyBytes);

        var pdbPath = Path.ChangeExtension(fullPath, ".pdb");
        if (File.Exists(pdbPath))
        {
            using var pdbStream = new MemoryStream(File.ReadAllBytes(pdbPath));
            return LoadFromStream(asmStream, pdbStream);
        }

        return LoadFromStream(asmStream);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name;
        if (string.IsNullOrEmpty(name))
            return null;

        // Share SDK and Avalonia UI framework assemblies with the host
        foreach (var prefix in SharedPrefixes)
        {
            if (name.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase))
            {
                return null; // fallback to Default AssemblyLoadContext
            }
        }

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
            return LoadAssemblyFromBytes(path);

        return null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return !string.IsNullOrEmpty(path) ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
    }
}
