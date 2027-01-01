using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Anagrafica;
using Orologio = PortPlanner.Web.Infrastructure.Orologio;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class UtentiController
    {
        private static DateOnly Oggi => Orologio.Oggi;

        [HttpGet]
        public virtual IActionResult New() => RedirectToAction(Actions.Edit());

        [HttpGet]
        public virtual async Task<IActionResult> Edit(Guid? id, DateOnly? settimana)
        {
            var model = new LavoratoreEditViewModel { Id = id };
            if (id.HasValue)
            {
                var dati = await _anagrafica.Query(new DatiLavoratoreQuery { DipendenteId = id.Value });
                if (dati == null)
                    return NotFound();
                model.SetLavoratore(dati);
            }
            else
            {
                model.DataAssunzione = Oggi;
            }
            return await MostraModulo(model, settimana);
        }

        [HttpPost]
        public virtual async Task<IActionResult> Edit(LavoratoreEditViewModel model)
        {
            var id = model.Id;
            if (!ModelState.IsValid)
                return await MostraModulo(model);

            SalvaLavoratoreDTO risultato;
            try
            {
                risultato = await _anagrafica.Handle(model.ToSalvaLavoratoreCommand(Oggi));
            }
            catch (OperazioneNonConsentitaException e)
            {
                ModelState.AddModelError(string.Empty, e.Message);
                return await MostraModulo(model);
            }
            if (!risultato.Id.HasValue)
                return NotFound();

            TempData["MessaggioLavoratore"] = id.HasValue
                ? $"Dati di {risultato.NomeCompleto} aggiornati"
                : $"Lavoratore creato: {risultato.NomeCompleto}";
            if (risultato.Precedenti != null)
            {
                TempData["LavoratoreUndoId"] = ChiaveUndo(risultato.Id.Value);
                TempData["LavoratoreUndoDati"] = JsonSerializer.Serialize(risultato.Precedenti);
            }
            else
            {
                TempData["LavoratoreCreatoId"] = ChiaveUndo(risultato.Id.Value);
                TempData["LavoratoreCreatoVersione"] = risultato.Versione;
            }
            return RedirectToAction(Actions.Dettaglio(risultato.Id.Value, null));
        }

        [HttpPost]
        public virtual async Task<IActionResult> AnnullaModifica(Guid id)
        {
            if (TempData["LavoratoreUndoId"] as string != ChiaveUndo(id) ||
                TempData["LavoratoreUndoDati"] is not string json)
                return Conflict("Questa modifica non può più essere annullata.");

            const string conflitto = "I dati sono cambiati e non possono essere ripristinati.";
            var dati = JsonSerializer.Deserialize<DatiLavoratore>(json);
            SalvaLavoratoreDTO risultato;
            try
            {
                risultato = await _anagrafica.Handle(new SalvaLavoratoreCommand
                {
                    DipendenteId = id,
                    Dati = dati,
                    Oggi = Oggi
                });
            }
            catch (OperazioneNonConsentitaException)
            {
                return Conflict(conflitto);
            }
            if (!risultato.Id.HasValue)
                return Conflict(conflitto);
            TempData["MessaggioLavoratore"] = "Dati precedenti ripristinati.";
            return RedirectToAction(Actions.Dettaglio(id, null));
        }

        private static string ChiaveUndo(Guid id) => $"lavoratore:{id}";

        private async Task<IActionResult> MostraModulo(LavoratoreEditViewModel model, DateOnly? settimana = null)
        {
            var id = model.Id;
            var dettaglio = id.HasValue
                ? await _anagrafica.Query(new DettaglioDipendenteQuery { DipendenteId = id.Value, Oggi = Oggi })
                : null;
            if (id.HasValue && dettaglio == null)
                return NotFound();
            if (dettaglio != null)
            {
                model.TipoContratto = dettaglio.TipoContratto;
                model.Disponibilita = await CaricaDisponibilita(id.Value, dettaglio.TipoContratto, settimana, true);
            }
            model.Team = dettaglio?.Team;
            return View(nameof(Edit), model);
        }
    }
}
