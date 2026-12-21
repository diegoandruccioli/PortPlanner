using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.SignalR;

namespace PortPlanner.Web
{
    public static class Container
    {
        public static void RegisterTypes(IServiceCollection container)
        {
            // Servizi usati da tutte le funzioni.
            container.AddScoped<SharedService>();
            container.AddScoped<IPublishDomainEvents, SignalrPublishDomainEvents>();

            // Gestisce l’anagrafica e i profili dei lavoratori.
            container.AddScoped<AnagraficaService>();
            container.AddScoped<ProfiloService>();

            // Gestisce i team, il coordinamento delle scritture e gli annullamenti.
            container.AddScoped<TeamService>();
            container.AddSingleton<TeamMutationGate>();
            container.AddSingleton<TeamUndoStore>();

            // Pianifica gli slot, valida i vincoli e conserva i token di annullamento.
            container.AddScoped<PianificazioneService>();
            container.AddScoped<ValidazioneService>();
            container.AddSingleton<AnnullaSlotStore>();

            // Fornisce i turni e il riepilogo delle ore.
            container.AddScoped<TurniService>();

            // Gestisce le richieste di lavoratori.
            container.AddScoped<RichiesteService>();

            // Gestisce le assenze dei lavoratori.
            container.AddScoped<AssenzeService>();

            // Gestisce disponibilità e preferenze di slot.
            container.AddScoped<DisponibilitaService>();

            // Gestisce gli avvisi dei capigruppo.
            container.AddScoped<AvvisiService>();

            // Gestisce le notifiche dei lavoratori.
            container.AddScoped<NotificheService>();
        }
    }
}
