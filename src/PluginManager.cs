using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using DeepIsland.Plugins;

namespace DeepIsland
{
    internal sealed class LoadedPlugin
    {
        public LoadedPlugin(IIslandPlugin plugin, string sourcePath)
        {
            Plugin = plugin;
            SourcePath = sourcePath;
        }

        public IIslandPlugin Plugin { get; }

        public string SourcePath { get; }

        /// <summary>Set when Initialize or GetWidgets threw; the plugin is kept in the list but skipped.</summary>
        public string? Error { get; set; }
    }

    /// <summary>
    /// Collectible load context so a plugin can be unloaded and replaced without restarting the app.
    /// Framework and contract assemblies always come from the host, which keeps IIslandPlugin's
    /// type identity shared between the island and every plugin.
    /// </summary>
    internal sealed class PluginLoadContext : AssemblyLoadContext
    {
        private static readonly string ContractAssemblyName = typeof(IIslandPlugin).Assembly.GetName().Name!;

        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginPath)
            : base(Path.GetFileNameWithoutExtension(pluginPath), isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (string.Equals(assemblyName.Name, ContractAssemblyName, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            try
            {
                return Default.LoadFromAssemblyName(assemblyName);
            }
            catch (Exception)
            {
                // Not available to the host: fall back to assemblies shipped next to the plugin.
            }

            string? path = _resolver.ResolveAssemblyToPath(assemblyName);
            return path is null ? null : LoadFromAssemblyPath(path);
        }
    }

    internal sealed class PluginHost : IPluginHost
    {
        private readonly Func<SystemMetrics> _metricsProvider;
        private string? _dataDirectory;

        public PluginHost(string pluginId, Func<SystemMetrics> metricsProvider)
        {
            Id = pluginId;
            _metricsProvider = metricsProvider;
        }

        public string Id { get; }

        public string DataDirectory => _dataDirectory ??= CreateDataDirectory();

        public SystemMetrics Metrics => _metricsProvider();

        public void Log(string message) => Debug.WriteLine($"[plugin:{Id}] {message}");

        private string CreateDataDirectory()
        {
            string safeId = new(Id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_').ToArray());
            if (safeId.Length == 0)
            {
                safeId = "plugin";
            }

            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DeepIsland",
                "PluginData",
                safeId);
            Directory.CreateDirectory(path);
            return path;
        }
    }

    internal sealed class PluginManager
    {
        private const int MaxWidgets = 3;

        private readonly List<LoadedPlugin> _plugins = new();
        private readonly List<PluginLoadContext> _contexts = new();
        private readonly List<string> _errors = new();
        private readonly Func<SystemMetrics> _metricsProvider;

        public PluginManager(Func<SystemMetrics> metricsProvider)
        {
            _metricsProvider = metricsProvider;
        }

        public IReadOnlyList<LoadedPlugin> Plugins => _plugins;

        public IReadOnlyList<string> Errors => _errors;

        public static string BundledPluginDirectory => Path.Combine(AppContext.BaseDirectory, "Plugins");

        public static string UserPluginDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DeepIsland",
            "Plugins");

        public IEnumerable<string> Directories
        {
            get
            {
                yield return BundledPluginDirectory;
                yield return UserPluginDirectory;
            }
        }

        public void Load()
        {
            try
            {
                // Make the drop folder easy to find even on a fresh machine.
                Directory.CreateDirectory(UserPluginDirectory);
            }
            catch (Exception ex)
            {
                _errors.Add($"{UserPluginDirectory}: {ex.Message}");
            }

            foreach (string directory in Directories)
            {
                string[] files;
                try
                {
                    if (!Directory.Exists(directory))
                    {
                        continue;
                    }

                    files = Directory.GetFiles(directory, "*.dll", SearchOption.TopDirectoryOnly);
                }
                catch (Exception ex)
                {
                    _errors.Add($"{directory}: {ex.Message}");
                    continue;
                }

                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                {
                    LoadFile(file);
                }
            }
        }

        public void Unload()
        {
            foreach (LoadedPlugin loaded in _plugins)
            {
                try
                {
                    loaded.Plugin.Shutdown();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Plugin '{loaded.Plugin.Id}' Shutdown failed: {ex.Message}");
                }
            }

            _plugins.Clear();
            _errors.Clear();

            foreach (PluginLoadContext context in _contexts)
            {
                context.Unload();
            }

            _contexts.Clear();
        }

        public List<PluginWidget> CollectWidgets()
        {
            var widgets = new List<PluginWidget>();
            foreach (LoadedPlugin loaded in _plugins)
            {
                if (loaded.Error is not null)
                {
                    continue;
                }

                try
                {
                    IReadOnlyList<PluginWidget>? items = loaded.Plugin.GetWidgets();
                    if (items is null)
                    {
                        continue;
                    }

                    foreach (PluginWidget widget in items)
                    {
                        if (widget is null)
                        {
                            continue;
                        }

                        widgets.Add(widget);
                        if (widgets.Count >= MaxWidgets)
                        {
                            return widgets;
                        }
                    }
                }
                catch (Exception ex)
                {
                    loaded.Error = ex.Message;
                    _errors.Add($"{loaded.Plugin.Name}: {ex.Message}");
                }
            }

            return widgets;
        }

        private void LoadFile(string path)
        {
            PluginLoadContext? context = null;
            try
            {
                context = new PluginLoadContext(path);
                Assembly assembly = context.LoadFromAssemblyPath(path);
                var created = new List<LoadedPlugin>();

                foreach (Type type in GetLoadableTypes(assembly))
                {
                    if (!typeof(IIslandPlugin).IsAssignableFrom(type) || type.IsAbstract || type.IsInterface)
                    {
                        continue;
                    }

                    if (type.GetConstructor(Type.EmptyTypes) is null)
                    {
                        _errors.Add($"{Path.GetFileName(path)}: {type.FullName} needs a public parameterless constructor");
                        continue;
                    }

                    var plugin = (IIslandPlugin)Activator.CreateInstance(type)!;
                    if (string.IsNullOrWhiteSpace(plugin.Id))
                    {
                        _errors.Add($"{Path.GetFileName(path)}: {type.FullName} returned an empty Id");
                        continue;
                    }

                    if (_plugins.Any(p => string.Equals(p.Plugin.Id, plugin.Id, StringComparison.OrdinalIgnoreCase)) ||
                        created.Any(p => string.Equals(p.Plugin.Id, plugin.Id, StringComparison.OrdinalIgnoreCase)))
                    {
                        _errors.Add($"{Path.GetFileName(path)}: duplicate plugin id '{plugin.Id}' ignored");
                        continue;
                    }

                    var loaded = new LoadedPlugin(plugin, path);
                    try
                    {
                        plugin.Initialize(new PluginHost(plugin.Id, _metricsProvider));
                    }
                    catch (Exception ex)
                    {
                        loaded.Error = ex.Message;
                        _errors.Add($"{plugin.Name}: Initialize failed - {ex.Message}");
                    }

                    created.Add(loaded);
                }

                if (created.Count == 0)
                {
                    context.Unload();
                    if (!_errors.Any(e => e.StartsWith(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)))
                    {
                        _errors.Add($"{Path.GetFileName(path)}: no IIslandPlugin implementation found");
                    }

                    return;
                }

                _contexts.Add(context);
                _plugins.AddRange(created);
            }
            catch (Exception ex)
            {
                context?.Unload();
                _errors.Add($"{Path.GetFileName(path)}: {ex.Message}");
            }
        }

        private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                return ex.Types.Where(t => t is not null).Select(t => t!);
            }
        }
    }
}
