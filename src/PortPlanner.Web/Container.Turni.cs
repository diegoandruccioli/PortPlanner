using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Turni;

namespace PortPlanner.Web
{
    public partial class Container
    {
        private static void RegistraTurni(IServiceCollection container)
        {
            container.AddScoped<TurniService>();
        }
    }
}
