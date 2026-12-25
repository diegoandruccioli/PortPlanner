using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.SignalR.Hubs.Events;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class UtentiController
    {
        [HttpPost]
        public virtual async Task<IActionResult> CambiaContratto(
            Guid id,
            TipoContratto nuovoTipo,
            int? oreSettimanali,
            string versione)
        {
            try
            {
                var risultato = await _anagrafica.Handle(new CambiaContrattoCommand
                {
                    DipendenteId = id,
                    NuovoTipo = nuovoTipo,
                    OreSettimanali = oreSettimanali,
                    Versione = versione,
                    Oggi = Orologio.Oggi,
                    Istante = Orologio.Adesso,
                    Mittente = Identita.NomeCompleto
                });
                await Pubblica(new HomeAggiornataEvent());
                await Pubblica(new AvvisiCambiatiEvent());
                await PubblicaNotificheCambiate(id, Array.Empty<Guid>());
                TempData["MessaggioLavoratore"] = nuovoTipo == TipoContratto.AChiamata
                    ? $"Contratto di {risultato.Nome} cambiato: ora è a chiamata"
                    : $"Contratto di {risultato.Nome} cambiato: ora è a contratto, {risultato.OreSettimanali} h";

                var snapshot = risultato.Snapshot ?? string.Empty;
                var chiave = ChiaveUndo(id);
                if ((snapshot.Length + risultato.Versione.Length) <= 3000)
                {
                    TempData["ContrattoUndoId"] = chiave;
                    TempData["ContrattoUndoSnapshot"] = snapshot;
                    TempData["ContrattoUndoVersione"] = risultato.Versione;
                }
            }
            catch (InvalidOperationException ex)
            {
                TempData["ErroreLavoratore"] = ex.Message;
            }

            return RedirectToAction(Actions.Dettaglio(id, null));
        }

        [HttpPost]
        public virtual async Task<IActionResult> AnnullaCambioContratto(Guid id)
        {
            if (TempData["ContrattoUndoId"] as string != ChiaveUndo(id)
                || TempData["ContrattoUndoSnapshot"] is not string snapshot
                || TempData["ContrattoUndoVersione"] is not string versione)
                return Conflict("Questo cambio non può più essere annullato.");

            try
            {
                await _anagrafica.Handle(new AnnullaCambioContrattoCommand
                {
                    DipendenteId = id,
                    Snapshot = snapshot,
                    Versione = versione,
                    Oggi = Orologio.Oggi,
                    Istante = Orologio.Adesso
                });
                await Pubblica(new HomeAggiornataEvent());
                await Pubblica(new AvvisiCambiatiEvent());
                await PubblicaNotificheCambiate(id, Array.Empty<Guid>());
                TempData["MessaggioLavoratore"] = "Contratto precedente ripristinato.";
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(ex.Message);
            }

            return RedirectToAction(Actions.Dettaglio(id, null));
        }
    }
}
