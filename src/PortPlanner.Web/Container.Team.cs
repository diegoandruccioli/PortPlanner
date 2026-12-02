using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web
{
    public partial class Container
    {
        private static void RegistraTeam(IServiceCollection container)
        {
            container.AddScoped<TeamService>();
            container.AddSingleton<TeamMutationGate>();
            container.AddSingleton<TeamUndoStore>();
        }
    }
}
