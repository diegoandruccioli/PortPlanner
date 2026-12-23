using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Turni;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Controller della schermata personale dei turni del dipendente.
    public partial class TurniController : DipendenteBaseController
    {
        private readonly TurniService _turni;

        public TurniController(TurniService turni)
        {
            _turni = turni;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index()
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var oggi = Orologio.Oggi;
            var dati = await _turni.Query(new TurniDipendenteQuery
            {
                DipendenteId = Identita.DipendenteId.Value,
                Istante = Orologio.Adesso,
                Oggi = oggi
            });
            var turniOggi = dati.Giorni.SingleOrDefault(g => g.Data == oggi)?.Turni ?? new();

            var modello = new IndexViewModel
            {
                NomeCompleto = Identita.NomeCompleto,
                Iniziali = Identita.Iniziali,
                Oggi = oggi,
                AChiamata = dati.TipoContratto == TipoContratto.AChiamata,
                TurniOggi = turniOggi,
                ProssimiTurni = dati.Giorni.Where(g => g.Data > oggi).ToList()
            };
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                return PartialView("_ElencoTurni", modello);

            return View(modello);
        }
    }
}
