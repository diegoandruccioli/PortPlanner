using System;
using JsonSerializer = System.Text.Json.JsonSerializer;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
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
        private readonly AssenzeService _assenze;

        public ProfiloController(ProfiloService profilo, DisponibilitaService disponibilita, AssenzeService assenze)
        {
            _profilo = profilo;
            _disponibilita = disponibilita;
            _assenze = assenze;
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

            var assenze = await _assenze.Query(new AssenzeDipendenteQuery
            {
                DipendenteId = Identita.DipendenteId.Value
            });

            return View(new ProfiloViewModel
            {
                Dati = dati,
                Iniziali = Identita.Iniziali,
                Assenze = assenze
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
            TempData.Remove(SnapshotDisponibilitaTempDataKey);
            TempData.Remove(SnapshotPreferenzeTempDataKey);
            if (!ModelState.IsValid)
            {
                Alerts.AddError(this, "Le preferenze inviate non sono valide.", 6000);
                return RedirectToAction(nameof(Preferenze));
            }

            try
            {
                var salvate = await _disponibilita.Handle(new SalvaPreferenzeSlotCommand
                {
                    DipendenteId = Identita.DipendenteId.Value,
                    Slot = model.Slot
                });
                TempData[SnapshotPreferenzeTempDataKey] = JsonSerializer.Serialize(salvate.Snapshot);
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                return RedirectToAction(nameof(Preferenze));
            }

            Alerts.AddSuccess(this, "Preferenze di slot salvate correttamente", 4000);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> AnnullaPreferenze()
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var dipendenteId = Identita.DipendenteId.Value;
            TempData.Remove(SnapshotDisponibilitaTempDataKey);
            var json = TempData[SnapshotPreferenzeTempDataKey] as string;
            TempData.Remove(SnapshotPreferenzeTempDataKey);
            var snapshot = json == null ? null : JsonSerializer.Deserialize<RipristinaPreferenzeSlotCommand>(json);
            if (snapshot == null || snapshot.DipendenteId != dipendenteId)
            {
                Alerts.AddError(this, "L'annullamento non è più disponibile.", 6000);
                return RedirectToAction(nameof(Index));
            }

            try
            {
                await _disponibilita.Handle(snapshot);
            }
            catch (InvalidOperationException)
            {
                Alerts.AddError(this, "L'annullamento non è più disponibile.", 6000);
                return RedirectToAction(nameof(Index));
            }

            Alerts.AddSuccess(this, "Preferenze di slot ripristinate.", 4000);
            return RedirectToAction(nameof(Index));
        }
    }
}
