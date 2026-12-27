using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class UtentiController : SupervisoreBaseController
    {
        private readonly AnagraficaService _anagrafica;

        private readonly DisponibilitaService _disponibilita;
        private readonly ValidazioneService _validazione;

        static UtentiController()
        {
            ModelUnbinderHelpers.ModelUnbinders.Add(typeof(UtentiIndexViewModel), new SimplePropertyModelUnbinder());
        }

        public UtentiController(AnagraficaService anagrafica, DisponibilitaService disponibilita, ValidazioneService validazione)
        {
            _anagrafica = anagrafica;
            _disponibilita = disponibilita;
            _validazione = validazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Dettaglio(Guid id, DateOnly? settimana)
        {
            var dipendente = await _anagrafica.Query(new DettaglioDipendenteQuery
            {
                DipendenteId = id,
                Oggi = Orologio.Oggi
            });
            if (dipendente == null)
                return NotFound();

            var istante = Orologio.Adesso;
            var model = new DettaglioUtenteViewModel();
            model.SetDipendente(dipendente);
            model.SetTurni(await _anagrafica.Query(new TurniLavoratoreQuery
            {
                DipendenteId = id,
                Istante = istante
            }));
            model.SetVincoli(await _validazione.Query(new RiepilogoVincoliQuery { DipendenteId = id, Data = Oggi, Istante = istante }));
            model.SetOre(await _validazione.Query(new RiepilogoOreQuery { DipendenteId = id, Data = Oggi, Istante = istante }));
            model.SetCambioContratto(await _anagrafica.Query(
                new AnteprimaCambioContrattoQuery { DipendenteId = id, Oggi = Oggi, Istante = istante }));
            model.SetDisponibilita(await CaricaDisponibilita(id, dipendente.TipoContratto, settimana, false));
            return View(model);
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(UtentiIndexViewModel model)
        {
            var elenco = await _anagrafica.Query(model.ToElencoDipendentiQuery(Orologio.Oggi, null));
            model.SetElenco(elenco);

            return View(model);
        }
    }
}
