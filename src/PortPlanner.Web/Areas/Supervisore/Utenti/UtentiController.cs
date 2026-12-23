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
            ViewData["Turni"] = await _anagrafica.Query(new TurniLavoratoreQuery
            {
                DipendenteId = id,
                Istante = istante
            });
            ViewData["Vincoli"] = await _validazione.Query(new RiepilogoVincoliQuery { DipendenteId = id, Data = Oggi, Istante = istante });
            ViewData["Ore"] = await _validazione.Query(new RiepilogoOreQuery { DipendenteId = id, Data = Oggi, Istante = istante });
            ViewData["CambioContratto"] = await _anagrafica.Query(
                new AnteprimaCambioContrattoQuery { DipendenteId = id, Oggi = Oggi, Istante = istante });
            await CaricaDisponibilita(id, dipendente.TipoContratto, settimana);
            return View(dipendente);
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(string ricerca, string team, Ruolo? ruolo,
            TipoContratto? tipoContratto, string filtroPatente, TipoPatente? tipoPatente, StatoFiltroPatente? statoPatente,
            bool soloConAvvisi, bool conAvvisiSuiTurni, OrdinamentoDipendenti ordinamento,
            bool decrescente, int pagina = 1)
        {
            if (!string.IsNullOrWhiteSpace(filtroPatente))
            {
                (tipoPatente, statoPatente) = UtentiIndexViewModel.DecodificaFiltroPatente(filtroPatente);
            }

            var senzaTeam = string.Equals(team, "senza", StringComparison.OrdinalIgnoreCase);
            Guid? teamId = Guid.TryParse(team, out var idTeam) ? idTeam : null;
            var qry = new ElencoDipendentiQuery
            {
                Ricerca = ricerca,
                TeamId = teamId,
                SenzaTeam = senzaTeam,
                Ruolo = ruolo,
                TipoContratto = tipoContratto,
                TipoPatente = tipoPatente,
                StatoPatente = statoPatente,
                SoloConAvvisi = soloConAvvisi,
                ConAvvisiSuiTurni = conAvvisiSuiTurni,
                Ordinamento = Enum.IsDefined(ordinamento) ? ordinamento : OrdinamentoDipendenti.Cognome,
                Decrescente = decrescente,
                Pagina = pagina,
                Oggi = Orologio.Oggi
            };

            var elenco = await _anagrafica.Query(qry);
            return View(UtentiIndexViewModel.Da(elenco, qry));
        }
    }
}
