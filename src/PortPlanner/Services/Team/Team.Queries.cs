using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;

namespace PortPlanner.Services.GestioneTeam
{
    public class ElencoTeamQuery
    {
        public DateOnly DataRiferimento { get; set; }
    }

    public class TeamElencoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public Guid CapogruppoId { get; set; }
        public string Capogruppo { get; set; }
        public int NumeroMembri { get; set; }
        public int NumeroGruisti { get; set; }
        public int NumeroMulettisti { get; set; }
        public int NumeroOperai { get; set; }
        public int NumeroAssegnazioni { get; set; }
        public int NumeroBarcheGestite { get; set; }
        public int NumeroRichiesteStoriche { get; set; }
        public List<string> Anomalie { get; set; } = new();
        public List<TeamMembroDTO> Membri { get; set; } = new();
    }

    public class TeamMembroDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public Ruolo RuoloPrincipale { get; set; }
        public List<Ruolo> Ruoli { get; set; } = new();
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
                .Include(t => t.Capogruppo).ThenInclude(d => d.Utente)
                .Include(t => t.Membri).ThenInclude(d => d.Utente)
                .Include(t => t.Membri).ThenInclude(d => d.Ruoli)
                .Include(t => t.Membri).ThenInclude(d => d.Patenti)
                .OrderBy(t => t.Nome)
                .ToListAsync();
            var assegnazioni = await _dbContext.AssegnazioniTeam.AsNoTracking().ToListAsync();
            var gestioni = await _dbContext.GestioniBarche.AsNoTracking().ToListAsync();
            var richieste = await _dbContext.Richieste.AsNoTracking().ToListAsync();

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

                return new TeamElencoDTO
                {
                    Id = t.Id,
                    Nome = t.Nome,
                    CapogruppoId = t.CapogruppoId,
                    Capogruppo = $"{t.Capogruppo.Utente.Nome} {t.Capogruppo.Utente.Cognome}",
                    NumeroMembri = membri.Count,
                    NumeroGruisti = membri.Count(PuoFareGruista),
                    NumeroMulettisti = membri.Count(PuoFareMuletista),
                    NumeroOperai = membri.Count,
                    NumeroAssegnazioni = assegnazioni.Count(a => a.TeamId == t.Id),
                    NumeroBarcheGestite = gestioni.Count(g => g.TeamGestoreId == t.Id),
                    NumeroRichiesteStoriche = richieste.Count(r => r.TeamRichiedenteId == t.Id),
                    Anomalie = anomalie,
                    Membri = membri.Select(d => new TeamMembroDTO
                    {
                        Id = d.Id,
                        Nome = $"{d.Utente.Nome} {d.Utente.Cognome}",
                        RuoloPrincipale = d.RuoloPrincipale,
                        Ruoli = RuoliAbilitati(d),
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
                .Where(d => d.TeamId == teamId)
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

        private static bool PuoFareGruista(Dipendente d) =>
            d.RuoloPrincipale == Ruolo.Gruista || d.Ruoli.Any(r => r.Ruolo == Ruolo.Gruista);

        private static bool PuoFareMuletista(Dipendente d) =>
            d.RuoloPrincipale == Ruolo.Muletista || d.Ruoli.Any(r => r.Ruolo == Ruolo.Muletista);

        private static List<Ruolo> RuoliAbilitati(Dipendente d)
        {
            var ruoli = d.Ruoli.Select(r => r.Ruolo).Append(d.RuoloPrincipale).ToHashSet();
            ruoli.Add(Ruolo.Operaio);
            return ruoli.OrderBy(r => r).ToList();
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
