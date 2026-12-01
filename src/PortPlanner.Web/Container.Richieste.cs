using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Web
{
    public partial class Container
    {
        private static void RegistraRichieste(IServiceCollection container)
        {
            container.AddScoped<RichiesteService>();
        }
    }
}
