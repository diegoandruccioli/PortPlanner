using System;
using System.Runtime.CompilerServices;

namespace PortPlanner.Tests
{
    internal static class AmbienteDiTest
    {
        // I runner Linux ammettono pochi sorveglianti di file e ogni app di test ne apre diversi:
        // nei test i file si controllano a intervalli.
        [ModuleInitializer]
        internal static void Prepara() =>
            Environment.SetEnvironmentVariable("DOTNET_USE_POLLING_FILE_WATCHER", "true");
    }
}
