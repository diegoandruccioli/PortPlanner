using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class OreController : SupervisoreBaseController
    {
        private readonly AnagraficaService _anagrafica;
        private readonly ValidazioneService _validazione;
        private readonly AssenzeService _assenze;

        public OreController(AnagraficaService anagrafica, ValidazioneService validazione, AssenzeService assenze)
        {
            _anagrafica = anagrafica;
            _validazione = validazione;
            _assenze = assenze;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(string ricerca, DateOnly? settimana,
            bool viciniAlLimite, TipoContratto? tipoContratto, int pagina = 1)
        {
            var oggi = Orologio.Oggi;
            var istante = Orologio.Adesso;
            var lunedi = RegoleContrattuali.InizioSettimana(settimana ?? oggi);
            var domenica = FineSettimana(lunedi);
            var ids = viciniAlLimite ? await _validazione.Query(new ViciniAlLimiteStraordinariQuery(lunedi.Year)) : null;
            var elenco = await _anagrafica.Query(new ElencoDipendentiQuery
            {
                Ricerca = ricerca, TipoContratto = tipoContratto, DipendenteIds = ids, Pagina = pagina, Oggi = oggi
            });
            var assenze = await _assenze.Query(new AssenzeDelPeriodoQuery { Dal = lunedi, Al = domenica });
            var righe = new List<RigaOreViewModel>();
            foreach (var persona in elenco.Dipendenti)
            {
                var ore = await _validazione.Query(new RiepilogoOreQuery
                {
                    DipendenteId = persona.Id, Data = lunedi, Istante = istante
                });
                righe.Add(new RigaOreViewModel(persona, ore));
            }
            return View(new OreIndexViewModel(ricerca, tipoContratto, viciniAlLimite,
                lunedi, domenica, elenco.Pagina, elenco.NumeroPagine, elenco.TotaleElementi, righe, assenze));
        }

        private static DateOnly FineSettimana(DateOnly lunedi) =>
            lunedi > DateOnly.MaxValue.AddDays(-6) ? DateOnly.MaxValue : lunedi.AddDays(6);
    }
}
