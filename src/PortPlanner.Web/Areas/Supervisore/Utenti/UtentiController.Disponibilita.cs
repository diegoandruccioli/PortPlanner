using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class UtentiController
    {
        private void ImpostaMessaggioDisponibilita(string messaggio)
        {
            TempData.Remove("LavoratoreUndoId");
            TempData.Remove("LavoratoreUndoDati");
            TempData.Remove("LavoratoreCreatoId");
            TempData.Remove("LavoratoreCreatoVersione");
            TempData["MessaggioLavoratore"] = messaggio;
        }

        private async Task<DisponibilitaLavoratoreViewModel> CaricaDisponibilita(Guid id, TipoContratto contratto,
            DateOnly? settimana, bool modifica)
        {
            var oggi = Oggi;
            var settimanaCorrente = oggi.InizioSettimana();
            var model = new DisponibilitaLavoratoreViewModel
            {
                Id = id, Modifica = modifica, SettimanaCorrente = settimanaCorrente
            };
            model.SetPreferenze(await _disponibilita.Query(new PreferenzeSlotQuery { DipendenteId = id }));
            if (contratto == TipoContratto.AChiamata)
            {
                var inizio = (settimana ?? oggi).InizioSettimana();
                model.SetSettimana(await _disponibilita.Query(new DisponibilitaSettimanaQuery
                {
                    DipendenteId = id, InizioSettimana = inizio > DateOnly.MaxValue.AddDays(-6) ? settimanaCorrente : inizio,
                    Oggi = oggi
                }));
            }
            return model;
        }

        [HttpPost]
        public virtual async Task<IActionResult> SalvaPreferenze(PreferenzeViewModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest();
            try
            {
                await _disponibilita.Handle(model.ToSalvaPreferenzeSlotCommand());
                ImpostaMessaggioDisponibilita("Preferenze di slot aggiornate.");
                return RedirectToAction(Actions.Dettaglio(model.Id, null));
            }
            catch (OperazioneNonConsentitaException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpPost]
        public virtual async Task<IActionResult> SalvaDisponibilita(DisponibilitaViewModel model)
        {
            var settimana = model.Settimana;
            if (!ModelState.IsValid || settimana != settimana.InizioSettimana() ||
                settimana > DateOnly.MaxValue.AddDays(-6) ||
                model.Disponibili.Any(g => g < settimana || g > settimana.AddDays(6)))
                return BadRequest();

            try
            {
                var oggi = Oggi;
                var corrente = await _disponibilita.Query(model.ToDisponibilitaSettimanaQuery(oggi));
                await _disponibilita.Handle(model.ToSalvaDisponibilitaCommand(corrente, oggi));
                ImpostaMessaggioDisponibilita("Disponibilità aggiornata.");
                return RedirectToAction(Actions.Dettaglio(model.Id, settimana));
            }
            catch (OperazioneNonConsentitaException ex)
            {
                return BadRequest(ex.Message);
            }
        }
    }
}
