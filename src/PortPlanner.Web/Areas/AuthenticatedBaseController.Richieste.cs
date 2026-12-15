using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.SignalR.Hubs.Events;

namespace PortPlanner.Web.Areas
{
    public partial class AuthenticatedBaseController
    {
        private RichiesteService Richieste => HttpContext.RequestServices.GetRequiredService<RichiesteService>();

        protected async Task PreparaRichieste(Guid? capogruppo)
        {
            var scadenza = await Richieste.Handle(new ScadiRichiesteCommand { Istante = Orologio.Adesso });
            ViewData["RichiesteInAttesa"] = await Richieste.Query(new ContaRichiesteInAttesaQuery(capogruppo));
            if (scadenza.Richieste.Count > 0)
                await Pubblica(new AvvisiCambiatiEvent());
        }

        protected async Task<IActionResult> ElencoRichieste(FiltriRichieste filtri, Guid? capogruppo)
        {
            if (!RichiestePagina.Schede.Contains(filtri.Stato))
                filtri.Stato = StatoRichiesta.InAttesa;
            if (!Enum.IsDefined(filtri.Giorni))
                filtri.Giorni = GiorniRichieste.Prossimi7;

            var elenco = await Richieste.Query(new RichiesteRicevuteQuery(capogruppo, Orologio.Adesso,
                filtri.Stato, filtri.Giorni, filtri.Persona, filtri.TeamRichiedente, filtri.TeamPersona, filtri.Destinatario));
            return View("Index", new RichiestePagina(elenco, filtri, !capogruppo.HasValue));
        }

        protected Task<IActionResult> DecidiRichiesta(Guid id, bool accetta) => EseguiDecisione(async () =>
        {
            var utente = UtenteRichieste();
            var istante = Orologio.Adesso;
            var esito = accetta
                ? await Richieste.Handle(new AccettaRichiestaCommand { RichiestaId = id, DecisoreId = utente, Istante = istante })
                : await Richieste.Handle(new RifiutaRichiestaCommand { RichiestaId = id, DecisoreId = utente, Istante = istante });
            var store = HttpContext.RequestServices.GetRequiredService<AnnullaSlotStore>();
            var gettone = store.Registra(utente, new AnnullaDecisioneRichiesta(esito.Id, esito.DecisioneId.Value, accetta));
            await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
            return new { gettone };
        });

        protected Task<IActionResult> AnnullaRichiestaDecisa(string gettone) => EseguiDecisione(async () =>
        {
            var utente = UtenteRichieste();
            var store = HttpContext.RequestServices.GetRequiredService<AnnullaSlotStore>();
            if (store.Prendi(gettone, utente) is not AnnullaDecisioneRichiesta decisione)
                throw new InvalidOperationException("L'annullamento non è più disponibile.");

            var istante = Orologio.Adesso;
            if (decisione.Accettata)
            {
                var esito = await Richieste.Handle(new AnnullaAccettazioneCommand
                {
                    RichiestaId = decisione.RichiestaId, DecisioneId = decisione.DecisioneId, DecisoreId = utente, Istante = istante
                });
                await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
                return esito;
            }
            return await Richieste.Handle(new AnnullaRifiutoCommand
            {
                RichiestaId = decisione.RichiestaId, DecisioneId = decisione.DecisioneId, DecisoreId = utente, Istante = istante
            });
        });

        private async Task<IActionResult> EseguiDecisione<T>(Func<Task<T>> comando)
        {
            try
            {
                return await Esegui(comando);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { errore = ex.Message });
            }
        }

        private Guid UtenteRichieste() => Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id)
            ? id : throw new InvalidOperationException("Utente non riconosciuto.");

        private sealed record AnnullaDecisioneRichiesta(Guid RichiestaId, Guid DecisioneId, bool Accettata);
    }
}
