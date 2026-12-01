using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Notifiche;

namespace PortPlanner.Web
{
    public partial class Container
    {
        private static void RegistraNotifiche(IServiceCollection container)
        {
            container.AddScoped<NotificheService>();
        }
    }
}
