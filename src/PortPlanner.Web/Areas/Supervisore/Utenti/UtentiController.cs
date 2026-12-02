using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class UtentiController : SupervisoreBaseController
    {
        private readonly AnagraficaService _anagrafica;

        public UtentiController(AnagraficaService anagrafica)
        {
            _anagrafica = anagrafica;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Dettaglio(Guid id)
        {
            var dipendente = await _anagrafica.Query(new DettaglioDipendenteQuery(id, DateOnly.FromDateTime(DateTime.Today)));
            return dipendente == null ? NotFound() : View(dipendente);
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
