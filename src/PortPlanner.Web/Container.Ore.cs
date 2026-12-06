using System;
using Microsoft.Extensions.DependencyInjection;

namespace PortPlanner.Web
{
    public partial class Container
    {
        private static void RegistraOre(IServiceCollection container)
        {
            container.AddSingleton(TimeProvider.System);
        }
    }
}
