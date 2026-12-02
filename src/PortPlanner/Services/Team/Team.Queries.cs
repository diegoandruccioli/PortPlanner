using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Services.GestioneTeam
{
    public class ElencoTeamQuery
    {
        public DateOnly DataRiferimento { get; set; }
        public DateTimeOffset Istante { get; set; } = DateTimeOffset.UtcNow;
    }

    public class TeamElencoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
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

    public record RichiestaBloccanteDTO(StatoRichiesta Stato, DateOnly Data, Slot Slot);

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
            var teams = await _dbContext.Team
                .AsNoTracking()
                .Where(t => t.DataArchiviazione == null)
                .Include(t => t.Capogruppo).ThenInclude(d => d.Utente)
                .Include(t => t.Membri).ThenInclude(d => d.Utente)
                .Include(t => t.Membri).ThenInclude(d => d.Patenti)
                .OrderBy(t => t.Nome)
                .ToListAsync();
            var assegnazioni = await _dbContext.AssegnazioniTeam.AsNoTracking().ToListAsync();
            var gestioni = await _dbContext.GestioniBarche.AsNoTracking().ToListAsync();
            var richieste = await _dbContext.Richieste.AsNoTracking().ToListAsync();

            var assenze = (await _assenze.Query(new AssenzeDelGiornoQuery { Data = qry.DataRiferimento }))
                .ToDictionary(a => a.DipendenteId);

            return teams.Select(t =>
            {
                var membri = t.Membri
                    .OrderBy(d => d.RuoloPrincipale)
                    .ThenBy(d => d.Utente.Cognome)
                    .ThenBy(d => d.Utente.Nome)
                    .ToList();
                var anomalie = membri
                    .SelectMany(d => d.AnomalieAnagraficheAl(qry.DataRiferimento)
                        .Select(a => $"{a} ({d.Utente.Nome} {d.Utente.Cognome})"))
                    .ToList();

                var richiesteTeam = richieste.Where(r => r.TeamRichiedenteId == t.Id).ToList();
                var bloccanti = richiesteTeam.Where(r => RichiesteTempo.BloccaEliminazioneTeam(r, qry.Istante))
                    .OrderBy(r => r.Data).ThenBy(r => r.Slot)
                    .Select(r => new RichiestaBloccanteDTO(r.Stato, r.Data, r.Slot)).ToList();

                return new TeamElencoDTO
                {
                    Id = t.Id,
                    Nome = t.Nome,
                    CapogruppoId = t.CapogruppoId,
                    Capogruppo = $"{t.Capogruppo.Utente.Nome} {t.Capogruppo.Utente.Cognome}",
                    AssenzaCapogruppo = assenze.GetValueOrDefault(t.CapogruppoId),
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
                        Nome = $"{d.Utente.Nome} {d.Utente.Cognome}",
                        RuoloPrincipale = d.RuoloPrincipale,
                        Patenti = string.Join(" · ", d.Patenti.OrderBy(p => p.Tipo).Select(p =>
                            $"{(p.Tipo == TipoPatente.Gru ? "Gru" : "Muletto")} {NomeStato(p.StatoAl(qry.DataRiferimento))}")),
                        Anomalie = d.AnomalieAnagraficheAl(qry.DataRiferimento),
                        IsCapogruppo = d.Id == t.CapogruppoId
                    }).ToList()
                };
            }).ToList();
        }

        public async Task<List<TeamPersonaDisponibileDTO>> PersoneSenzaTeam()
        {
            return await _dbContext.Dipendenti.AsNoTracking()
                .Where(d => d.TeamId == null)
                .Include(d => d.Utente)
                .OrderBy(d => d.Utente.Cognome).ThenBy(d => d.Utente.Nome)
                .Select(d => new TeamPersonaDisponibileDTO
                {
                    Id = d.Id,
                    Nome = d.Utente.Nome + " " + d.Utente.Cognome,
                    Ruolo = d.RuoloPrincipale
                })
                .ToListAsync();
        }

        public async Task<List<TeamPersonaDisponibileDTO>> Membri(Guid teamId)
        {
            return await _dbContext.Dipendenti.AsNoTracking()
                .Where(d => d.TeamId == teamId && d.Team.DataArchiviazione == null)
                .Include(d => d.Utente)
                .OrderBy(d => d.Utente.Cognome).ThenBy(d => d.Utente.Nome)
                .Select(d => new TeamPersonaDisponibileDTO
                {
                    Id = d.Id,
                    Nome = d.Utente.Nome + " " + d.Utente.Cognome,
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

    public class TeamPersonaDisponibileDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public Ruolo Ruolo { get; set; }
    }
}
