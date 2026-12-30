using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.GestioneTeam
{
    public class ElencoTeamQuery
    {
        public DateOnly DataRiferimento { get; set; }
        public required DateTimeOffset Istante { get; set; }
    }

    public class TeamElencoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public Guid Versione { get; set; }
        public Guid CapogruppoId { get; set; }
        public string Capogruppo { get; set; }
        public AssenzaDelGiornoDTO AssenzaCapogruppo { get; set; }
        public int NumeroMembri { get; set; }
        public int NumeroGruisti { get; set; }
        public int NumeroMulettisti { get; set; }
        public int NumeroOperai { get; set; }
        public int NumeroAssegnazioni { get; set; }
        public int NumeroAssegnazioniStoriche { get; set; }
        public int NumeroBarcheGestite { get; set; }
        public int NumeroRichiesteStoriche { get; set; }
        public List<RichiestaBloccanteDTO> RichiesteBloccanti { get; set; } = new();
        public List<string> Anomalie { get; set; } = new();
        public List<TeamMembroDTO> Membri { get; set; } = new();
    }

    public class RichiestaBloccanteDTO
    {
        public StatoRichiesta Stato { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
    }

    public class TeamMembroDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public Ruolo RuoloPrincipale { get; set; }
        public string Patenti { get; set; }
        public List<string> Anomalie { get; set; } = new();
        public bool IsCapogruppo { get; set; }
    }

    public partial class TeamService
    {
        public async Task<List<TeamElencoDTO>> Query(ElencoTeamQuery qry)
        {
            var teams = await TeamAttiviConMembri()
                .OrderBy(t => t.Nome)
                .ToListAsync();
            var assegnazioni = await _dbContext.AssegnazioniTeam.AsNoTracking().ToListAsync();
            var gestioni = await _dbContext.GestioniBarche.AsNoTracking().ToListAsync();
            var richieste = await _dbContext.Richieste.AsNoTracking().ToListAsync();

            var assenze = (await Assenza.DelGiorno(_dbContext, new AssenzeDelGiornoQuery { Data = qry.DataRiferimento }))
                .ToDictionary(a => a.DipendenteId);

            return teams.Select(t =>
            {
                var membri = MembriOrdinati(t).ToList();
                var anomalie = membri
                    .SelectMany(d => d.AnomalieAnagraficheAl(qry.DataRiferimento)
                        .Select(a => $"{a} ({d.Utente.NomeCompleto})"))
                    .ToList();

                var richiesteTeam = richieste.Where(r => r.TeamRichiedenteId == t.Id).ToList();
                var bloccanti = richiesteTeam.Where(r => RichiesteTempo.BloccaEliminazioneTeam(r, qry.Istante))
                    .OrderBy(r => r.Data).ThenBy(r => r.Slot)
                    .Select(r => new RichiestaBloccanteDTO { Stato = r.Stato, Data = r.Data, Slot = r.Slot }).ToList();

                return new TeamElencoDTO
                {
                    Id = t.Id,
                    Nome = t.Nome,
                    Versione = t.Versione,
                    CapogruppoId = t.CapogruppoId.Value,
                    Capogruppo = t.Capogruppo.Utente.NomeCompleto,
                    AssenzaCapogruppo = assenze.GetValueOrDefault(t.CapogruppoId.Value),
                    NumeroMembri = membri.Count,
                    NumeroGruisti = membri.Count(d => d.RuoloPrincipale == Ruolo.Gruista),
                    NumeroMulettisti = membri.Count(d => d.RuoloPrincipale == Ruolo.Muletista),
                    NumeroOperai = membri.Count(d => d.RuoloPrincipale == Ruolo.Operaio),
                    NumeroAssegnazioni = assegnazioni.Count(a => a.TeamId == t.Id && RichiesteTempo.InizioSlot(a.Data, a.Slot) > qry.Istante),
                    NumeroAssegnazioniStoriche = assegnazioni.Count(a => a.TeamId == t.Id && RichiesteTempo.InizioSlot(a.Data, a.Slot) <= qry.Istante),
                    NumeroBarcheGestite = gestioni.Count(g => g.TeamGestoreId == t.Id),
                    NumeroRichiesteStoriche = richiesteTeam.Count - bloccanti.Count,
                    RichiesteBloccanti = bloccanti,
                    Anomalie = anomalie,
                    Membri = membri.Select(d => new TeamMembroDTO
                    {
                        Id = d.Id,
                        Nome = d.Utente.NomeCompleto,
                        RuoloPrincipale = d.RuoloPrincipale,
                        Patenti = string.Join(" · ", d.Patenti.OrderBy(p => p.Tipo).Select(p =>
                            $"{(p.Tipo == TipoPatente.Gru ? "Gru" : "Muletto")} {NomeStato(p.StatoAl(qry.DataRiferimento))}")),
                        Anomalie = d.AnomalieAnagraficheAl(qry.DataRiferimento),
                        IsCapogruppo = d.Id == t.CapogruppoId
                    }).ToList()
                };
            }).ToList();
        }

        private IQueryable<Team> TeamAttiviConMembri() => _dbContext.Team
            .AsNoTracking()
            .Where(t => t.DataArchiviazione == null)
            .Include(t => t.Capogruppo).ThenInclude(d => d.Utente)
            .Include(t => t.Membri).ThenInclude(d => d.Utente)
            .Include(t => t.Membri).ThenInclude(d => d.Patenti);

        private static IOrderedEnumerable<Dipendente> MembriOrdinati(Team team) => team.Membri
            .OrderBy(d => d.RuoloPrincipale)
            .ThenBy(d => d.Utente.Cognome)
            .ThenBy(d => d.Utente.Nome);

        public async Task<List<TeamPersonaDisponibileDTO>> Query(PersoneSenzaTeamQuery qry)
        {
            return await _dbContext.Dipendenti.AsNoTracking()
                .Where(d => d.TeamId == null && d.TipoContratto == TipoContratto.AContratto)
                .Include(d => d.Utente)
                .OrderBy(d => d.Utente.Cognome).ThenBy(d => d.Utente.Nome)
                .Select(d => new TeamPersonaDisponibileDTO
                {
                    Id = d.Id,
                    Nome = d.Utente.NomeCompleto,
                    Ruolo = d.RuoloPrincipale
                })
                .ToListAsync();
        }

        private static string NomeStato(StatoPatente stato) => stato switch
        {
            StatoPatente.InScadenza => "in scadenza",
            StatoPatente.Scaduta => "scaduta",
            _ => "valida"
        };
    }

    public class PersoneSenzaTeamQuery
    {
    }

    public class TeamPersonaDisponibileDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public Ruolo Ruolo { get; set; }
    }

    public class DatiMembriTeamQuery
    {
        public DateOnly DataRiferimento { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class TurnoMembroDTO
    {
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public string Barca { get; set; }
        public Guid TeamId { get; set; }
    }

    public class CandidatoMembroDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public Guid? TeamId { get; set; }
        public Ruolo Ruolo { get; set; }
        public bool IdoneoCapogruppo { get; set; }
        public PatenteRuoloDTO Patente { get; set; }
        public List<TurnoMembroDTO> TurniFuturi { get; set; }
    }

    public partial class TeamService
    {
        public async Task<List<CandidatoMembroDTO>> Query(DatiMembriTeamQuery qry)
        {
            var persone = await _dbContext.Dipendenti.AsNoTracking()
                .Where(d => d.TeamId == null || d.Team.DataArchiviazione == null)
                .Include(d => d.Utente).Include(d => d.Patenti)
                .OrderBy(d => d.Utente.Cognome).ThenBy(d => d.Utente.Nome).ToListAsync();
            var turni = await _dbContext.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.AssegnazioneTeam.Data >= qry.DataRiferimento.AddDays(-1))
                .Select(p => new
                {
                    p.DipendenteId, p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot,
                    p.AssegnazioneTeam.Barca.Nome, p.AssegnazioneTeam.TeamId
                }).ToListAsync();
            var perPersona = turni.Where(t => RichiesteTempo.InizioSlot(t.Data, t.Slot) > qry.Istante)
                .OrderBy(t => t.Data).ThenBy(t => t.Slot).ThenBy(t => t.Nome).ToLookup(t => t.DipendenteId);
            return persone.Select(p => new CandidatoMembroDTO
            {
                Id = p.Id,
                Nome = p.Utente.NomeCompleto,
                TeamId = p.TeamId,
                Ruolo = p.RuoloPrincipale,
                IdoneoCapogruppo = p.TipoContratto == TipoContratto.AContratto,
                Patente = PianificazioneService.PatentePer(p, p.RuoloPrincipale, qry.DataRiferimento),
                TurniFuturi = perPersona[p.Id].Select(t => new TurnoMembroDTO
                {
                    Data = t.Data,
                    Slot = t.Slot,
                    Barca = t.Nome,
                    TeamId = t.TeamId
                }).ToList()
            })
                .OrderBy(p => p.TeamId.HasValue)
                .ThenBy(p => PianificazioneService.GruppoPatente(p.Patente)).ToList();
        }
    }
}
