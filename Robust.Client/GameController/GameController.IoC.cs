using System;
using System.Collections.Generic;
using System.Reflection;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Reflection;

namespace Robust.Client
{
    // Partial of GameController to initialize IoC and some other low-level systems like it.
    internal sealed partial class GameController
    {
        private static void InitIoC(DisplayMode mode, IDependencyCollection deps)
        {
            ClientIoC.RegisterIoC(mode, deps);
            deps.BuildGraph();
            RegisterReflection(deps);
        }

        internal static void RegisterReflection(IDependencyCollection deps)
        {
            var assemblies = new List<Assembly>
            {
                typeof(IConfigurationManager).Assembly,
                Assembly.GetExecutingAssembly()
            };

            deps.Resolve<IReflectionManager>().LoadAssemblies(assemblies);
        }
    }
}
