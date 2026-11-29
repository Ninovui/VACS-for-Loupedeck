using System.Reflection;
using System.Runtime.InteropServices;
using VacsTests;

// PluginApi and its dependencies are loaded from the installed service.
const string service = @"C:\Program Files\Logi\LogiPluginService\";
Environment.SetEnvironmentVariable("PATH", service + ";" + Environment.GetEnvironmentVariable("PATH"));
AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    var path = service + new AssemblyName(e.Name).Name + ".dll";
    return File.Exists(path) ? Assembly.LoadFrom(path) : null;
};
NativeLibrary.Load(service + "libSkiaSharp.dll");

return Checks.Run(args);
