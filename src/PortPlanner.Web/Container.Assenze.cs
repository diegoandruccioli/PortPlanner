using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Web
{
    public partial class Container
    {
        private static void RegistraAssenze(IServiceCollection container)
        {
            container.AddScoped<AssenzeService>();
        }
    }
}
