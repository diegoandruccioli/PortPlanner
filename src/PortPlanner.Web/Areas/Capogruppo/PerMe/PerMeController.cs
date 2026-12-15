using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.Turni;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Gestisce la pagina personale desktop del capogruppo.
    public partial class PerMeController : CapogruppoBaseController
    {
        private readonly TurniService _turni;
        private readonly ProfiloService _profilo;
        private readonly DisponibilitaService _disponibilita;

        public PerMeController(TurniService turni, ProfiloService profilo, DisponibilitaService disponibilita)
        {
            _turni = turni;
            _profilo = profilo;
            _disponibilita = disponibilita;
        }

        [HttpGet("/Capogruppo/Turni")]
        public virtual IActionResult TurniLegacy()
        {
            return RedirectPermanent("/Capogruppo/PerMe#turni");
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index()
        {
            if (Identita.DipendenteId is not { } dipendenteId)
                return Forbid();

            var oggi = Orologio.Oggi;
            var istante = Orologio.Adesso;
            var turni = await _turni.Query(new TurniDipendenteQuery
            {
                DipendenteId = dipendenteId,
                Oggi = oggi,
                Istante = istante
            });
            var profilo = await _profilo.Query(new ProfiloQuery
            {
                DipendenteId = dipendenteId,
                Oggi = oggi,
                Istante = istante
            });
            if (profilo == null)
                return NotFound();

            return View(IndexViewModel.Crea(turni, profilo, Identita.Iniziali));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> SalvaPreferenze(IndexViewModel model)
        {
            if (Identita.DipendenteId is not { } dipendenteId)
                return Forbid();

            if (!ModelState.IsValid)
            {
                Alerts.AddError(this, "Le preferenze inviate non sono valide.", 6000);
                return Redirect($"{Url.Action(nameof(Index))}#profilo");
            }

            try
            {
                await _disponibilita.Handle(new SalvaPreferenzeSlotCommand
                {
                    DipendenteId = dipendenteId,
                    Slot = model.Slot
                });
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                return Redirect($"{Url.Action(nameof(Index))}#profilo");
            }

            Alerts.AddSuccess(this, "Preferenze di slot salvate correttamente", 4000);
            return Redirect($"{Url.Action(nameof(Index))}#profilo");
        }
    }
}
