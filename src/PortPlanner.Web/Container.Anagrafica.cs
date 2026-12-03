using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Anagrafica;

namespace PortPlanner.Web
{
    public partial class Container
    {
        private static void RegistraAnagrafica(IServiceCollection container)
        {
            container.AddScoped<AnagraficaService>();
            container.AddScoped<ProfiloService>();
        }
    }
}
