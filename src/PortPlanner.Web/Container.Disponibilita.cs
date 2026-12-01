using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Web
{
    public partial class Container
    {
        private static void RegistraDisponibilita(IServiceCollection container)
        {
            container.AddScoped<DisponibilitaService>();
        }
    }
}
