using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Reflection;
using Robust.Shared.Timing;

namespace Robust.Shared.ContentPack
{
    internal abstract partial class BaseModLoader : IPostInjectInit
    {
        [Dependency] protected IReflectionManager ReflectionManager = default!;
        [Dependency] protected ILogManager LogManager = default!;
        [Dependency] private IDependencyCollection _dependencies = default!;

        private readonly List<ModuleTestingCallbacks> _testingCallbacks = new();

        /// <summary>
        ///     Loaded assemblies.
        /// </summary>
        protected readonly List<ModInfo> Mods = new();

        protected ISawmill Sawmill { get; private set; } = default!;

        public IEnumerable<Assembly> LoadedModules => Mods.Select(p => p.GameAssembly);

        public Assembly GetAssembly(string name)
        {
            return Mods.Select(p => p.GameAssembly).Single(p => p.GetName().Name == name);
        }

        public void RegisterAlreadyLoadedAssembly(Assembly assembly)
        {
            InitMod(assembly);
        }

        private void LogDebugInit(string message)
        {
            if (OperatingSystem.IsAndroid())
            {
                try
                {
                    System.IO.File.AppendAllText("/data/data/io.spacestation14.android/files/debug_init.txt", message + "\n");
                }
                catch {}
            }
            else
            {
                System.Console.WriteLine(message);
            }
        }

        protected void InitMod(Assembly assembly)
        {
            var assemblyName = assembly.GetName().Name;
            LogDebugInit($"[InitMod] Initializing assembly: {assemblyName}");
            var mod = new ModInfo(assembly);

            if (!ReflectionManager.Assemblies.Any(a => a.GetName().Name == assemblyName))
            {
                ReflectionManager.LoadAssemblies(mod.GameAssembly);
            }
            else
            {
                LogDebugInit($"[InitMod] Assembly {assemblyName} is already registered in ReflectionManager by name. Skipping LoadAssemblies.");
            }

            Type[] types;
            try
            {
                types = mod.GameAssembly.GetTypes();
                LogDebugInit($"[InitMod] Assembly {assemblyName} has {types.Length} types.");
            }
            catch (ReflectionTypeLoadException rtle)
            {
                LogDebugInit($"[InitMod] ReflectionTypeLoadException for {assemblyName}: {rtle}");
                if (rtle.LoaderExceptions != null)
                {
                    foreach (var lex in rtle.LoaderExceptions)
                    {
                        LogDebugInit($"[InitMod] LoaderException: {lex}");
                    }
                }
                types = rtle.Types.Where(t => t != null).ToArray()!;
            }
            catch (TypeLoadException tle)
            {
                LogDebugInit($"[InitMod] TypeLoadException for {assemblyName}: {tle}");
                types = Array.Empty<Type>();
            }

            var entryPoints = new List<Type>();
            foreach (var t in types)
            {
                if (typeof(GameShared).IsAssignableFrom(t))
                {
                    entryPoints.Add(t);
                    LogDebugInit($"[InitMod] Found EntryPoint: {t.FullName}");
                }
            }

            foreach (var entryPoint in entryPoints)
            {
                try
                {
                    var entryPointInstance = (GameShared) Activator.CreateInstance(entryPoint)!;
                    entryPointInstance.Dependencies = _dependencies;
                    if (_testingCallbacks != null)
                    {
                        entryPointInstance.SetTestingCallbacks(_testingCallbacks);
                    }

                    mod.EntryPoints.Add(entryPointInstance);
                }
                catch (Exception ex)
                {
                    LogDebugInit($"[InitMod] Failed to instantiate EntryPoint {entryPoint}: {ex}");
                }
            }

            Mods.Add(mod);
            LogDebugInit($"[InitMod] Assembly {assemblyName} initialized successfully with {mod.EntryPoints.Count} entry points.");
        }

        public bool IsContentAssembly(Assembly typeAssembly)
        {
            foreach (var mod in Mods)
            {
                if (mod.GameAssembly == typeAssembly)
                {
                    return true;
                }
            }

            return false;
        }

        public void BroadcastRunLevel(ModRunLevel level)
        {
            foreach (var mod in Mods)
            {
                foreach (var entry in mod.EntryPoints)
                {
                    switch (level)
                    {
                        case ModRunLevel.PreInit:
                            entry.PreInit();
                            break;
                        case ModRunLevel.Init:
                            entry.Init();
                            break;
                        case ModRunLevel.PostInit:
                            entry.PostInit();
                            break;
                        default:
                            Sawmill.Error($"Unknown RunLevel: {level}");
                            break;
                    }
                }
            }
        }

        public void BroadcastUpdate(ModUpdateLevel level, FrameEventArgs frameEventArgs)
        {
            foreach (var module in Mods)
            {
                foreach (var entryPoint in module.EntryPoints)
                {
                    entryPoint.Update(level, frameEventArgs);
                }
            }
        }

        public void SetModuleBaseCallbacks(ModuleTestingCallbacks testingCallbacks)
        {
            _testingCallbacks.Add(testingCallbacks);
        }

        public void Shutdown()
        {
            foreach (var module in Mods)
            {
                foreach (var entryPoint in module.EntryPoints)
                {
                    entryPoint.Shutdown();
                }

                foreach (var entryPoint in module.EntryPoints)
                {
                    entryPoint.Dispose();
                }
            }
        }

        void IPostInjectInit.PostInject()
        {
            Sawmill = LogManager.GetSawmill("res.mod");
        }

        /// <summary>
        ///     Holds info about a loaded assembly.
        /// </summary>
        protected sealed class ModInfo
        {
            public ModInfo(Assembly gameAssembly)
            {
                GameAssembly = gameAssembly;
                EntryPoints = new List<GameShared>();
            }

            public Assembly GameAssembly { get; }
            public List<GameShared> EntryPoints { get; }
        }
    }
}
