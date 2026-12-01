using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Avvisi;

namespace PortPlanner.Web
{
    public partial class Container
    {
        private static void RegistraAvvisi(IServiceCollection container)
        {
            container.AddScoped<AvvisiService>();
        }
    }
}
