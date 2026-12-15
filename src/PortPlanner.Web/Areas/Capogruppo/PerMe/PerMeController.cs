using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Turni;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Gestisce la pagina personale desktop del capogruppo.
    public partial class PerMeController : CapogruppoBaseController
    {
        private readonly TurniService _turni;
        private readonly ProfiloService _profilo;

        public PerMeController(TurniService turni, ProfiloService profilo)
        {
            _turni = turni;
            _profilo = profilo;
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

            return View(PerMeIndexViewModel.Crea(turni, profilo, Identita.Iniziali));
        }
    }
}
