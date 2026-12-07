using System;
using System.IO;
using System.Reflection;

namespace LicenceIssuer
{
    /// <summary>
    /// Newtonsoft.Json travels inside the exe (an embedded resource, LicenceIssuer.csproj «EmbedNewtonsoft»), so the centre
    /// runs from any folder, even when the exe is opened alone (2026-12-07: opened from obj\Release\net48, which has no
    /// Newtonsoft.Json.dll, «إنشاء ملف الترخيص» failed with «Could not load file or assembly Newtonsoft.Json»). A copy beside
    /// the exe still wins: the runtime asks this handler only when it finds none.
    /// Register() runs first in Main, before any method that touches a Newtonsoft type is compiled.
    /// </summary>
    static class EmbeddedLibraries
    {
        const string NewtonsoftName = "Newtonsoft.Json";
        const string NewtonsoftResource = "LicenceIssuer.Newtonsoft.Json.dll";
        static readonly object Gate = new object();
        static Assembly newtonsoft;
        static bool registered;

        public static void Register()
        {
            lock (Gate)
            {
                if (registered) return;
                registered = true;
            }
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        static Assembly Resolve(object sender, ResolveEventArgs e)
        {
            if (!string.Equals(new AssemblyName(e.Name).Name, NewtonsoftName, StringComparison.OrdinalIgnoreCase)) return null;
            lock (Gate)
            {
                if (newtonsoft != null) return newtonsoft;
                using (var stream = typeof(EmbeddedLibraries).Assembly.GetManifestResourceStream(NewtonsoftResource))
                {
                    if (stream == null) return null;
                    using (var buffer = new MemoryStream())
                    {
                        stream.CopyTo(buffer);
                        newtonsoft = Assembly.Load(buffer.ToArray());
                    }
                }
                return newtonsoft;
            }
        }
    }
}
