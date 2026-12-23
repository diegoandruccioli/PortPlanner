using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Anagrafica
{
    public enum StatoFiltroPatente
    {
        Valida,
        InScadenza,
        Scaduta,
        SenzaPatente
    }

    public enum OrdinamentoDipendenti
    {
        Cognome,
        Ruolo,
        Team,
        Patente
    }

    public class ElencoDipendentiQuery
    {
        public PerimetroTeamCapogruppo Perimetro { get; init; }
        public string Ricerca { get; set; }
        public Guid? TeamId { get; set; }
        public bool SenzaTeam { get; set; }
        public Ruolo? Ruolo { get; set; }
        public TipoContratto? TipoContratto { get; set; }
        public IReadOnlyCollection<Guid> DipendenteIds { get; set; }
        public TipoPatente? TipoPatente { get; set; }
        public StatoFiltroPatente? StatoPatente { get; set; }
        public bool SoloConAvvisi { get; set; }
        public bool ConAvvisiSuiTurni { get; set; }
        public OrdinamentoDipendenti Ordinamento { get; set; } = OrdinamentoDipendenti.Cognome;
        public bool Decrescente { get; set; }
        public int Pagina { get; set; } = 1;
        public required DateOnly Oggi { get; set; }
    }

    public class ElencoDipendentiDTO
    {
        public const int ElementiPerPaginaFissi = 10;

        public int Pagina { get; set; }
        public int NumeroPagine { get; set; }
        public int TotaleElementi { get; set; }
        public int NumeroTotaleLavoratori { get; set; }
        public int NumeroSenzaTeam { get; set; }
        public List<FiltroTeamDTO> TeamDisponibili { get; set; }
        public List<DipendenteElencoDTO> Dipendenti { get; set; }
    }

    public class FiltroTeamDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public int NumeroLavoratori { get; set; }
    }

    public class DipendenteElencoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public string Cognome { get; set; }
        public string NomeCompleto { get; set; }
        public List<Ruolo> Ruoli { get; set; }
        public Guid? TeamId { get; set; }
        public string TeamNome { get; set; }
        public bool IsCapogruppo { get; set; }
        public TipoContratto TipoContratto { get; set; }
        public List<PatenteElencoDTO> Patenti { get; set; }
        public List<string> AnomalieAnagrafiche { get; set; }
        public bool HaAnomaliaAnagrafica => AnomalieAnagrafiche.Count > 0;
        public int NumeroAvvisiTurni { get; set; }
    }

    public class PatenteElencoDTO
    {
        public TipoPatente Tipo { get; set; }
        public StatoPatente Stato { get; set; }
        public DateOnly Scadenza { get; set; }
        public PatenteRuoloDTO Presentazione { get; init; }
    }

    public partial class AnagraficaService
    {
        private const int GiorniAvvisiTurni = 7;

        public async Task<ElencoDipendentiDTO> Query(ElencoDipendentiQuery qry)
        {
            var ricerca = NormalizzaRicerca(qry.Ricerca);
            var fonte = qry.Perimetro == null ? _dbContext.Dipendenti : DipendentiDelTeam(qry.Perimetro);
            var dipendenti = await fonte
                .AsNoTracking()
                .Include(d => d.Utente)
                .Include(d => d.Team)
                .Include(d => d.Ruoli)
                .Include(d => d.Patenti)
                .ToListAsync();

            var idCapigruppo = qry.Perimetro != null ? new List<Guid?> { qry.Perimetro.CapogruppoId } : await _dbContext.Team
                .AsNoTracking()
                .Where(t => t.DataArchiviazione == null)
                .Select(t => t.CapogruppoId)
                .ToListAsync();

            var ids = qry.DipendenteIds?.ToHashSet();
            var candidati = dipendenti.Where(d =>
                (ids == null || ids.Contains(d.Id)) &&
                (string.IsNullOrEmpty(ricerca)
                    || Contiene(d.Utente.Nome, ricerca)
                    || Contiene(d.Utente.Cognome, ricerca)
                    || Contiene(d.Utente.NomeCompleto, ricerca))
                && (!qry.TeamId.HasValue || d.TeamId == qry.TeamId)
                && (!qry.SenzaTeam || d.TeamId == null)
                && (!qry.Ruolo.HasValue || d.PuoFare(qry.Ruolo.Value))
                && (!qry.TipoContratto.HasValue || d.TipoContratto == qry.TipoContratto.Value))
                .ToList();

            var righe = new List<DipendenteElencoDTO>();
            foreach (var dipendente in candidati)
            {
                var patenti = dipendente.Patenti
                    .Select(p =>
                    {
                        var patente = PianificazioneService.PatentePer(dipendente, p.Tipo, qry.Oggi);
                        return new PatenteElencoDTO { Tipo = p.Tipo, Scadenza = p.Scadenza, Stato = patente.Stato.Value, Presentazione = patente };
                    })
                    .OrderBy(p => p.Tipo)
                    .ToList();

                if (!SoddisfaFiltroPatente(patenti, qry.TipoPatente, qry.StatoPatente))
                    continue;

                var anomalie = dipendente.AnomalieAnagraficheAl(qry.Oggi);

                if (qry.SoloConAvvisi && anomalie.Count == 0)
                    continue;

                righe.Add(new DipendenteElencoDTO
                {
                    Id = dipendente.Id,
                    Nome = dipendente.Utente.Nome,
                    Cognome = dipendente.Utente.Cognome,
                    NomeCompleto = dipendente.Utente.NomeCompleto,
                    Ruoli = RuoliDel(dipendente),
                    TeamId = dipendente.TeamId,
                    TeamNome = dipendente.Team?.Nome,
                    IsCapogruppo = idCapigruppo.Contains(dipendente.Id),
                    TipoContratto = dipendente.TipoContratto,
                    Patenti = patenti,
                    AnomalieAnagrafiche = anomalie
                });
            }

            var fineEsclusa = qry.Oggi.AddDays(GiorniAvvisiTurni);
            var conteggiAvvisi = (await _validazione.Query(new ConteggioAvvisiTurniQuery
            {
                DipendenteIds = righe.Select(r => r.Id).ToList(),
                Dal = qry.Oggi,
                FinoEsclusa = fineEsclusa,
                DataRiepilogo = qry.Oggi
            })).ToDictionary(c => c.DipendenteId, c => c.NumeroAvvisi);
            foreach (var riga in righe)
                riga.NumeroAvvisiTurni = conteggiAvvisi[riga.Id];

            if (qry.ConAvvisiSuiTurni)
                righe = righe.Where(r => r.NumeroAvvisiTurni > 0).ToList();

            var ordinati = Ordina(righe, qry.Ordinamento, qry.Decrescente).ToList();
            var numeroPagine = Math.Max(1, (int)Math.Ceiling(ordinati.Count / (double)ElencoDipendentiDTO.ElementiPerPaginaFissi));
            var pagina = Math.Clamp(qry.Pagina, 1, numeroPagine);
            var team = qry.Perimetro != null ? new List<FiltroTeamDTO>() : await _dbContext.Team.AsNoTracking()
                .Where(t => t.DataArchiviazione == null)
                .OrderBy(t => t.Nome)
                .Select(t => new FiltroTeamDTO { Id = t.Id, Nome = t.Nome, NumeroLavoratori = t.Membri.Count })
                .ToListAsync();

            return new ElencoDipendentiDTO
            {
                Pagina = pagina,
                NumeroPagine = numeroPagine,
                TotaleElementi = ordinati.Count,
                NumeroTotaleLavoratori = dipendenti.Count,
                NumeroSenzaTeam = dipendenti.Count(d => d.TeamId == null),
                TeamDisponibili = team,
                Dipendenti = ordinati.Skip((pagina - 1) * ElencoDipendentiDTO.ElementiPerPaginaFissi)
                    .Take(ElencoDipendentiDTO.ElementiPerPaginaFissi).ToList()
            };
        }

        private static string NormalizzaRicerca(string ricerca) =>
            string.Join(" ", (ricerca ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

        private static bool Contiene(string valore, string ricerca) =>
            (valore ?? string.Empty).ToLowerInvariant().Contains(ricerca, StringComparison.Ordinal);

        private static List<Ruolo> RuoliDel(Dipendente dipendente) =>
            new[] { dipendente.RuoloPrincipale }
                .Concat(dipendente.Ruoli.Select(r => r.Ruolo))
                .Distinct()
                .ToList();

        private static bool SoddisfaFiltroPatente(List<PatenteElencoDTO> patenti, TipoPatente? tipo, StatoFiltroPatente? stato)
        {
            if (!stato.HasValue)
                return !tipo.HasValue || patenti.Any(p => p.Tipo == tipo.Value);

            if (stato == StatoFiltroPatente.SenzaPatente)
                return tipo.HasValue
                    ? patenti.All(p => p.Tipo != tipo.Value)
                    : patenti.Count == 0;

            var statoDominio = stato.Value switch
            {
                StatoFiltroPatente.Valida => StatoPatente.Valida,
                StatoFiltroPatente.InScadenza => StatoPatente.InScadenza,
                StatoFiltroPatente.Scaduta => StatoPatente.Scaduta,
                _ => throw new ArgumentOutOfRangeException(nameof(stato))
            };

            return patenti.Any(p => (!tipo.HasValue || p.Tipo == tipo.Value) && p.Stato == statoDominio);
        }

        private static IEnumerable<DipendenteElencoDTO> Ordina(IEnumerable<DipendenteElencoDTO> righe,
            OrdinamentoDipendenti ordinamento, bool decrescente)
        {
            var elenco = righe.ToList();
            return ordinamento switch
            {
                OrdinamentoDipendenti.Ruolo => decrescente
                    ? elenco.OrderByDescending(d => d.Ruoli[0]).ThenBy(d => d.Cognome).ThenBy(d => d.Nome).ThenBy(d => d.Id)
                    : elenco.OrderBy(d => d.Ruoli[0]).ThenBy(d => d.Cognome).ThenBy(d => d.Nome).ThenBy(d => d.Id),
                OrdinamentoDipendenti.Team => decrescente
                    ? elenco.OrderBy(d => d.TeamNome == null).ThenByDescending(d => d.TeamNome).ThenBy(d => d.Cognome).ThenBy(d => d.Nome).ThenBy(d => d.Id)
                    : elenco.OrderBy(d => d.TeamNome == null).ThenBy(d => d.TeamNome).ThenBy(d => d.Cognome).ThenBy(d => d.Nome).ThenBy(d => d.Id),
                OrdinamentoDipendenti.Patente => decrescente
                    ? elenco.OrderByDescending(d => (PrioritaPatente(d, TipoPatente.Gru), PrioritaPatente(d, TipoPatente.Muletto)))
                        .ThenBy(d => d.Cognome).ThenBy(d => d.Nome).ThenBy(d => d.Id)
                    : elenco.OrderBy(d => (PrioritaPatente(d, TipoPatente.Gru), PrioritaPatente(d, TipoPatente.Muletto)))
                        .ThenBy(d => d.Cognome).ThenBy(d => d.Nome).ThenBy(d => d.Id),
                _ => decrescente
                    ? elenco.OrderByDescending(d => d.Cognome).ThenByDescending(d => d.Nome).ThenBy(d => d.Id)
                    : elenco.OrderBy(d => d.Cognome).ThenBy(d => d.Nome).ThenBy(d => d.Id)
            };
        }

        private static int PrioritaPatente(DipendenteElencoDTO dipendente, TipoPatente tipo)
        {
            var patente = dipendente.Patenti.SingleOrDefault(p => p.Tipo == tipo);
            if (patente == null) return 3;
            return patente.Stato switch
            {
                StatoPatente.Valida => 0,
                StatoPatente.InScadenza => 1,
                StatoPatente.Scaduta => 2,
                _ => 3
            };
        }
    }
}
