using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace NMCInjector.Loader
{
    public static class Loader
    {
        private static EventInfo _frameEvent;
        private static Delegate _handler;

        public static void Load()
        {
            try
            {
                Type application = FindType("UnityEngine.Application");
                _frameEvent = application.GetEvent("onBeforeRender");
                _handler = Delegate.CreateDelegate(
                    _frameEvent.EventHandlerType,
                    typeof(Loader).GetMethod(nameof(OnFrame), BindingFlags.NonPublic | BindingFlags.Static));
                _frameEvent.AddEventHandler(null, _handler);
            }
            catch (Exception e)
            {
                Report("Load failed: " + e.Message);
            }
        }

        private static void OnFrame()
        {
            _frameEvent.RemoveEventHandler(null, _handler);

            try
            {
                string path = File.ReadAllText(Path.Combine(Path.GetTempPath(), "nmc-inject.txt"));
                string name = AssemblyName.GetAssemblyName(path).Name;

                if (AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == name))
                {
                    Report(name + " is already loaded. Restart the game to load it again.");
                    return;
                }

                Type basePlugin = FindType("BepInEx.BaseUnityPlugin");
                Assembly plugin = Assembly.Load(File.ReadAllBytes(path));

                Type[] plugins = plugin.GetTypes()
                    .Where(t => !t.IsAbstract && basePlugin.IsAssignableFrom(t))
                    .ToArray();

                if (plugins.Length == 0)
                {
                    Report("No BepInEx plugin class found in " + name + ".");
                    return;
                }

                Type gameObject = FindType("UnityEngine.GameObject");
                Type unityObject = FindType("UnityEngine.Object");

                foreach (Type type in plugins)
                {
                    object host = Activator.CreateInstance(gameObject, "NMC_" + type.Name);
                    unityObject.GetMethod("DontDestroyOnLoad").Invoke(null, new[] { host });
                    gameObject.GetMethod("AddComponent", new[] { typeof(Type) })
                        .Invoke(host, new object[] { type });
                }

                Report("Loaded " + name + ". Any errors from its startup are in BepInEx/LogOutput.log.");
            }
            catch (Exception e)
            {
                Report("Load failed: " + (e.InnerException ?? e).Message);
            }
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);

                if (type != null)
                {
                    return type;
                }
            }

            throw new InvalidOperationException(fullName + " not found. Is BepInEx installed and running?");
        }

        private static void Report(string message)
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "nmc-inject-result.txt"), message);
        }
    }
}
