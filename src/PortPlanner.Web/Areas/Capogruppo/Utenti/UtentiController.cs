using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Areas.Supervisore;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    public partial class UtentiController : CapogruppoBaseController
    {
        private readonly AnagraficaService _anagrafica;
        private readonly AssenzeService _assenze;
        private readonly DisponibilitaService _disponibilita;
        private readonly TurniService _turni;
        private readonly ValidazioneService _validazione;

        public UtentiController(AnagraficaService anagrafica, AssenzeService assenze, DisponibilitaService disponibilita,
            TurniService turni, ValidazioneService validazione)
        {
            _anagrafica = anagrafica;
            _assenze = assenze;
            _disponibilita = disponibilita;
            _turni = turni;
            _validazione = validazione;
        }

        private PerimetroTeamCapogruppo Perimetro() =>
            Identita.TeamId is { } team && Identita.DipendenteId is { } capogruppo
                ? new PerimetroTeamCapogruppo { TeamId = team, CapogruppoId = capogruppo } : null;

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public virtual async Task<IActionResult> Index(string ricerca, Ruolo? ruolo, TipoContratto? tipoContratto,
            string filtroPatente, TipoPatente? tipoPatente, StatoFiltroPatente? statoPatente,
            bool soloConAvvisi, bool conAvvisiSuiTurni, OrdinamentoDipendenti ordinamento, bool decrescente, int pagina = 1)
        {
            var perimetro = Perimetro();
            if (perimetro == null)
                return View();

            if (!string.IsNullOrWhiteSpace(filtroPatente))
                (tipoPatente, statoPatente) = UtentiIndexViewModel.DecodificaFiltroPatente(filtroPatente);

            var qry = new ElencoDipendentiQuery
            {
                Perimetro = perimetro, Ricerca = ricerca, Ruolo = ruolo, TipoContratto = tipoContratto,
                TipoPatente = tipoPatente, StatoPatente = statoPatente, SoloConAvvisi = soloConAvvisi,
                ConAvvisiSuiTurni = conAvvisiSuiTurni,
                Ordinamento = Enum.IsDefined(ordinamento) ? ordinamento : OrdinamentoDipendenti.Cognome,
                Decrescente = decrescente, Pagina = pagina, Oggi = Orologio.Oggi
            };
            return View(UtentiIndexViewModel.Da(await _anagrafica.Query(qry), qry));
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public virtual async Task<IActionResult> Dettaglio(Guid id, DateOnly? settimana)
        {
            var perimetro = Perimetro();
            if (perimetro == null)
                return NotFound();

            var istante = Orologio.Adesso;
            var oggi = Orologio.OggiAl(istante);
            var dipendente = await _anagrafica.Query(new DettaglioDipendenteQuery
            {
                DipendenteId = id,
                Oggi = oggi,
                Perimetro = perimetro
            });
            if (dipendente == null)
                return NotFound();

            var turni = await _anagrafica.Query(new TurniLavoratoreQuery
            {
                DipendenteId = dipendente.Id,
                Istante = istante,
                Perimetro = perimetro
            });
            if (turni == null)
                return NotFound();

            ViewData["Turni"] = turni;
            ViewData["Vincoli"] = await _validazione.Query(new RiepilogoVincoliQuery
                { DipendenteId = dipendente.Id, Data = oggi, Istante = istante });
            ViewData["Ore"] = await _validazione.Query(new RiepilogoOreQuery
                { DipendenteId = dipendente.Id, Data = oggi, Istante = istante });
            var turniAnno = await _turni.Query(new TurniRiepilogoOreQuery
            {
                DipendenteId = dipendente.Id,
                Dal = new DateOnly(oggi.Year, 1, 1),
                Al = oggi,
                Istante = istante
            });
            ViewData["OreSvolteAnno"] = turniAnno.Where(t => t.Stato == StatoTurnoRiepilogo.Svolto).Sum(t => t.Ore);
            ViewData["AssenzeLavoratore"] = await _assenze.Query(new AssenzeDipendenteQuery { DipendenteId = dipendente.Id });
            ViewData["Preferenze"] = await _disponibilita.Query(new PreferenzeSlotQuery { DipendenteId = dipendente.Id });
            if (dipendente.TipoContratto == TipoContratto.AChiamata)
            {
                var inizio = (settimana ?? oggi).InizioSettimana();
                ViewData["Disponibilita"] = await _disponibilita.Query(new DisponibilitaSettimanaQuery
                {
                    DipendenteId = dipendente.Id, Oggi = oggi,
                    InizioSettimana = inizio > DateOnly.MaxValue.AddDays(-6) ? oggi.InizioSettimana() : inizio
                });
            }
            return View(dipendente);
        }
    }
}
