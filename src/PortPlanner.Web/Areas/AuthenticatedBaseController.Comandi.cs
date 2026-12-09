using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.SignalR;
using PortPlanner.Web.SignalR.Hubs.Events;

namespace PortPlanner.Web.Areas
{
    public partial class AuthenticatedBaseController
    {
        // Esegue un comando sullo slot di una barca. La data e l'ora le decide il server, non il browser;
        // una regola che impedisce l'operazione diventa una risposta 400 con il messaggio per l'utente.
        protected async Task<IActionResult> Esegui<TEsito>(ComandoSlot cmd, Func<Task<TEsito>> comando)
        {
            if (cmd == null)
                return BadRequest(new { errore = "Richiesta non valida." });

            cmd.Oggi = Orologio.Oggi;
            cmd.Istante = Orologio.Adesso;
            cmd.Mittente = Identita.NomeCompleto;

            return await Esegui(comando);
        }

        protected async Task<IActionResult> Esegui<TEsito>(Func<Task<TEsito>> comando)
        {
            try
            {
                var esito = await comando();
                await Pubblica(new HomeAggiornataEvent());
                await Pubblica(new AvvisiCambiatiEvent());
                return Json(esito);
            }
            catch (OperazioneNonConsentitaException ex)
            {
                return BadRequest(new { errore = ex.Message });
            }
        }

        protected async Task Pubblica(object evento)
        {
            var servizi = HttpContext?.RequestServices;
            if (servizi == null)
                return;

            var publisher = servizi.GetService<IPublishDomainEvents>();
            if (publisher == null)
                return;

            try
            {
                await publisher.Publish(evento);
            }
            catch (Exception ex)
            {
                servizi.GetRequiredService<ILogger<AuthenticatedBaseController>>()
                    .LogWarning(ex, "Pubblicazione SignalR non riuscita per {Evento}.", evento?.GetType().Name ?? "null");
            }
        }
    }
}
