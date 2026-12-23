using System;
using System.Collections.Generic;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class UtentiIndexViewModel
    {
        public bool SolaLettura { get; private init; }
        public string Ricerca { get; set; }
        public string TeamFiltro { get; set; }
        public Ruolo? Ruolo { get; set; }
        public TipoContratto? TipoContratto { get; set; }
        public TipoPatente? TipoPatente { get; set; }
        public StatoFiltroPatente? StatoPatente { get; set; }
        public string FiltroPatente { get; set; }
        public bool SoloConAvvisi { get; set; }
        public bool ConAvvisiSuiTurni { get; set; }
        public OrdinamentoDipendenti Ordinamento { get; set; }
        public bool Decrescente { get; set; }
        public int Pagina { get; set; }
        public int NumeroPagine { get; set; }
        public int TotaleElementi { get; set; }
        public int NumeroTotaleLavoratori { get; set; }
        public int NumeroSenzaTeam { get; set; }
        public List<FiltroTeamDTO> TeamDisponibili { get; set; }
        public List<DipendenteElencoDTO> Dipendenti { get; set; }

        public static UtentiIndexViewModel Da(ElencoDipendentiDTO elenco, ElencoDipendentiQuery qry)
        {
            return new UtentiIndexViewModel
            {
                SolaLettura = qry.Perimetro != null,
                Ricerca = qry.Ricerca,
                TeamFiltro = qry.SenzaTeam ? "senza" : qry.TeamId?.ToString(),
                Ruolo = qry.Ruolo,
                TipoContratto = qry.TipoContratto,
                TipoPatente = qry.TipoPatente,
                StatoPatente = qry.StatoPatente,
                FiltroPatente = ValoreFiltroPatente(qry.TipoPatente, qry.StatoPatente),
                SoloConAvvisi = qry.SoloConAvvisi,
                ConAvvisiSuiTurni = qry.ConAvvisiSuiTurni,
                Ordinamento = qry.Ordinamento,
                Decrescente = qry.Decrescente,
                Pagina = elenco.Pagina,
                NumeroPagine = elenco.NumeroPagine,
                TotaleElementi = elenco.TotaleElementi,
                NumeroTotaleLavoratori = elenco.NumeroTotaleLavoratori,
                NumeroSenzaTeam = elenco.NumeroSenzaTeam,
                TeamDisponibili = elenco.TeamDisponibili,
                Dipendenti = elenco.Dipendenti
            };
        }

        public Dictionary<string, string> ParametriPagina(int pagina) =>
            Parametri(pagina, Ordinamento, Decrescente);

        public Dictionary<string, string> ParametriOrdinamento(OrdinamentoDipendenti ordinamento) =>
            Parametri(1, ordinamento, Ordinamento == ordinamento && !Decrescente);

        private Dictionary<string, string> Parametri(int pagina, OrdinamentoDipendenti ordinamento, bool decrescente)
        {
            var parametri = new Dictionary<string, string>
            {
                ["ricerca"] = Ricerca ?? string.Empty,
                ["ruolo"] = Ruolo?.ToString() ?? string.Empty,
                ["tipoContratto"] = TipoContratto?.ToString() ?? string.Empty,
                ["tipoPatente"] = TipoPatente?.ToString() ?? string.Empty,
                ["statoPatente"] = StatoPatente?.ToString() ?? string.Empty,
                ["filtroPatente"] = FiltroPatente ?? string.Empty,
                ["soloConAvvisi"] = SoloConAvvisi.ToString().ToLowerInvariant(),
                ["conAvvisiSuiTurni"] = ConAvvisiSuiTurni.ToString().ToLowerInvariant(),
                ["ordinamento"] = ordinamento.ToString(),
                ["decrescente"] = decrescente.ToString().ToLowerInvariant(),
                ["pagina"] = pagina.ToString()
            };
            if (!SolaLettura)
                parametri["team"] = TeamFiltro ?? string.Empty;
            return parametri;
        }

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
