using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.Areas.Dipendente.Profilo;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Gestisce il profilo in sola lettura e le preferenze di slot del dipendente.
    public partial class ProfiloController : DipendenteBaseController
    {
        private readonly ProfiloService _profilo;
        private readonly DisponibilitaService _disponibilita;

        public ProfiloController(ProfiloService profilo, DisponibilitaService disponibilita)
        {
            _profilo = profilo;
            _disponibilita = disponibilita;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index()
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var dati = await _profilo.Query(new ProfiloQuery
            {
                DipendenteId = Identita.DipendenteId.Value,
                Oggi = Orologio.Oggi,
                Istante = Orologio.Adesso
            });
            if (dati == null)
                return NotFound();

            return View(new ProfiloViewModel
            {
                Dati = dati,
                Iniziali = Identita.Iniziali
            });
        }

        [HttpGet]
        public virtual async Task<IActionResult> Preferenze()
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var dati = await _profilo.Query(new ProfiloQuery
            {
                DipendenteId = Identita.DipendenteId.Value,
                Oggi = Orologio.Oggi,
                Istante = Orologio.Adesso
            });
            if (dati == null)
                return NotFound();

            return View(new PreferenzeViewModel
            {
                Slot = dati.Preferenze,
                NomeCompleto = dati.NomeCompleto,
                Iniziali = Identita.Iniziali,
                AChiamata = dati.TipoContratto == TipoContratto.AChiamata
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Preferenze(PreferenzeViewModel model)
        {
            if (Identita.DipendenteId == null)
                return Forbid();
            if (!ModelState.IsValid)
            {
                Alerts.AddError(this, "Le preferenze inviate non sono valide.", 6000);
                return RedirectToAction(nameof(Preferenze));
            }

            try
            {
                await _disponibilita.Handle(new SalvaPreferenzeSlotCommand
                {
                    DipendenteId = Identita.DipendenteId.Value,
                    Slot = model.Slot
                });
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                return RedirectToAction(nameof(Preferenze));
            }

            Alerts.AddSuccess(this, "Preferenze di slot salvate correttamente", 4000);
            return RedirectToAction(nameof(Index));
        }
    }
}
