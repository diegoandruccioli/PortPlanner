using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Shared;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class UtentiIndexViewModel : PagingViewModel
    {
        internal static readonly string[] Ordinamenti =
        {
            nameof(DipendenteElencoDTO.Cognome), nameof(DipendenteElencoDTO.RuoloPrincipale),
            nameof(DipendenteElencoDTO.TeamNome), nameof(DipendenteElencoDTO.PrioritaPatente)
        };

        public UtentiIndexViewModel()
        {
            OrderBy = nameof(DipendenteElencoDTO.Cognome);
            OrderByDescending = false;
            Dipendenti = new List<DipendenteElencoDTO>();
        }

        [IgnoreUnbind]
        public bool SolaLettura { get; private set; }
        public string Ricerca { get; set; }
        public string TeamFiltro { get; set; }
        public Ruolo? Ruolo { get; set; }
        public TipoContratto? TipoContratto { get; set; }
        public TipoPatente? TipoPatente { get; set; }
        public StatoFiltroPatente? StatoPatente { get; set; }
        public string FiltroPatente { get; set; }
        public bool SoloConAvvisi { get; set; }
        public bool ConAvvisiSuiTurni { get; set; }
        [IgnoreUnbind]
        public int NumeroTotaleLavoratori { get; set; }
        [IgnoreUnbind]
        public int NumeroSenzaTeam { get; set; }
        public List<FiltroTeamDTO> TeamDisponibili { get; set; }
        public List<DipendenteElencoDTO> Dipendenti { get; set; }

        internal void SetElenco(ElencoDipendentiDTO elenco)
        {
            TotalItems = elenco.TotaleElementi;
            NumeroTotaleLavoratori = elenco.NumeroTotaleLavoratori;
            NumeroSenzaTeam = elenco.NumeroSenzaTeam;
            TeamDisponibili = elenco.TeamDisponibili;
            Dipendenti = elenco.Dipendenti;
        }

        public ElencoDipendentiQuery ToElencoDipendentiQuery(DateOnly oggi, PerimetroTeamCapogruppo perimetro)
        {
            // I valori arrivano dall'indirizzo: quelli non ammessi tornano al predefinito.
            SolaLettura = perimetro != null;
            if (!Ordinamenti.Contains(OrderBy))
                OrderBy = nameof(DipendenteElencoDTO.Cognome);
            if (Page <= 0)
                Page = 1;
            if (PageSize <= 0)
                PageSize = 25;

            if (!string.IsNullOrWhiteSpace(FiltroPatente))
                (TipoPatente, StatoPatente) = DecodificaFiltroPatente(FiltroPatente);
            FiltroPatente = ValoreFiltroPatente(TipoPatente, StatoPatente);

            var senzaTeam = !SolaLettura && string.Equals(TeamFiltro, "senza", StringComparison.OrdinalIgnoreCase);
            Guid? teamId = !SolaLettura && Guid.TryParse(TeamFiltro, out var idTeam) ? idTeam : null;
            TeamFiltro = senzaTeam ? "senza" : teamId?.ToString();

            return new ElencoDipendentiQuery
            {
                Perimetro = perimetro,
                Ricerca = Ricerca,
                TeamId = teamId,
                SenzaTeam = senzaTeam,
                Ruolo = Ruolo,
                TipoContratto = TipoContratto,
                TipoPatente = TipoPatente,
                StatoPatente = StatoPatente,
                SoloConAvvisi = SoloConAvvisi,
                ConAvvisiSuiTurni = ConAvvisiSuiTurni,
                Paging = new Paging
                {
                    OrderBy = OrderBy,
                    OrderByDescending = OrderByDescending,
                    Page = Page,
                    PageSize = PageSize
                },
                Oggi = oggi
            };
        }

        // SG4MVC restituisce Task.FromResult: GetResult non blocca.
        public override IActionResult GetRoute() => SolaLettura
            ? MVC.Capogruppo.Utenti.Index(this).GetAwaiter().GetResult()
            : MVC.Supervisore.Utenti.Index(this).GetAwaiter().GetResult();

        public string OrderbyUrl<TProperty>(IUrlHelper url, System.Linq.Expressions.Expression<Func<DipendenteElencoDTO, TProperty>> expression) => base.OrderbyUrl(url, expression);

        public string OrderbyCss<TProperty>(HttpContext context, System.Linq.Expressions.Expression<Func<DipendenteElencoDTO, TProperty>> expression) => base.OrderbyCss(context, expression);

        public static (TipoPatente? Tipo, StatoFiltroPatente? Stato) DecodificaFiltroPatente(string filtro)
        {
            if (string.IsNullOrWhiteSpace(filtro))
                return (null, null);

            var parti = filtro.Split(':', 2);
            if (parti.Length != 2)
                return (null, null);

            TipoPatente? tipo = null;
            StatoFiltroPatente? stato = null;
            if (parti[0] != "*")
            {
                if (!Enum.TryParse(parti[0], true, out TipoPatente tipoValore) || !Enum.IsDefined(tipoValore))
                    return (null, null);
                tipo = tipoValore;
            }
            if (parti[1] != "*")
            {
                if (!Enum.TryParse(parti[1], true, out StatoFiltroPatente statoValore) || !Enum.IsDefined(statoValore))
                    return (null, null);
                stato = statoValore;
            }

            return (tipo, stato);
        }

        private static string ValoreFiltroPatente(TipoPatente? tipo, StatoFiltroPatente? stato) =>
            !tipo.HasValue && !stato.HasValue
                ? string.Empty
                : $"{tipo?.ToString() ?? "*"}:{stato?.ToString() ?? "*"}";
    }
}
