using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web
{
    public partial class Container
    {
        private static void RegistraPianificazione(IServiceCollection container)
        {
            container.AddScoped<PianificazioneService>();
            container.AddScoped<ValidazioneService>();
            container.AddSingleton<AnnullaSlotStore>();
        }
    }
}
