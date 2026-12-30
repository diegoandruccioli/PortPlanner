using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.GestioneTeam
{
    public class TeamCapogruppoQuery
    {
        public Guid TeamId { get; set; }
        public Guid CapogruppoId { get; set; }
        public DateOnly Oggi { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class TeamCapogruppoDTO
    {
        public string Nome { get; set; }
        public string Capogruppo { get; set; }
        public DateOnly Oggi { get; set; }
        public IReadOnlyList<MembroTeamCapogruppoDTO> Membri { get; set; }
    }

    public class MembroTeamCapogruppoDTO
    {
        public string Nome { get; set; }
        public bool IsCapogruppo { get; set; }
        public Ruolo RuoloPrincipale { get; set; }
        public IReadOnlyList<RuoloMembroTeamDTO> Ruoli { get; set; }
        public IReadOnlyList<string> Anomalie { get; set; }
        public AssenzaDelGiornoDTO Assenza { get; set; }
        public int OreSvolte { get; set; }
        public int OreAssegnate { get; set; }
    }

    public class RuoloMembroTeamDTO
    {
        public Ruolo Ruolo { get; set; }
        public PatenteRuoloDTO Patente { get; set; }
    }

    public partial class TeamService
    {
        public async Task<TeamCapogruppoDTO> Query(TeamCapogruppoQuery qry)
        {
            var team = await TeamAttiviConMembri()
                .Include(t => t.Membri).ThenInclude(d => d.Ruoli)
                .SingleOrDefaultAsync(t => t.Id == qry.TeamId && t.CapogruppoId == qry.CapogruppoId
                    && t.Capogruppo.TeamId == t.Id);
            if (team == null)
                return null;

            var dipendenti = team.Membri.Select(d => d.Id).ToArray();
            var assenze = (await Assenza.DelGiorno(_dbContext, new AssenzeDelGiornoQuery { Data = qry.Oggi, Dipendenti = dipendenti }))
                .ToDictionary(a => a.DipendenteId);
            var ore = await TurniService.RiepilogoOre(_dbContext, dipendenti, qry.Oggi.InizioSettimana(), qry.Oggi.FineSettimana(), qry.Istante);
            var ruoliInTurno = (await _dbContext.AssegnazioniPersone.AsNoTracking()
                .Where(p => dipendenti.Contains(p.DipendenteId) && !p.NonSvolto
                    && p.AssegnazioneTeam.TeamId == qry.TeamId && p.AssegnazioneTeam.Data == qry.Oggi)
                .Select(p => new { p.DipendenteId, p.Ruolo }).Distinct().ToListAsync())
                .ToLookup(p => p.DipendenteId, p => p.Ruolo);

            var membri = MembriOrdinati(team).Select(d =>
            {
                var ruoli = Enum.GetValues<Ruolo>()
                    .Where(r => d.PuoFare(r) && (r != Ruolo.Operaio || r == d.RuoloPrincipale))
                    .OrderByDescending(r => r == d.RuoloPrincipale)
                    .Select(r => new RuoloMembroTeamDTO
                    {
                        Ruolo = r,
                        Patente = PianificazioneService.PatentePer(d, r, qry.Oggi)
                    })
                    .ToArray();
                var anomalie = d.AnomalieAnagraficheAl(qry.Oggi)
                    .Union(ruoliInTurno[d.Id].SelectMany(r => d.AnomalieDiTurno(r, qry.Oggi))).ToArray();
                return new MembroTeamCapogruppoDTO
                {
                    Nome = d.Utente.NomeCompleto,
                    IsCapogruppo = d.Id == qry.CapogruppoId,
                    RuoloPrincipale = d.RuoloPrincipale,
                    Ruoli = ruoli,
                    Anomalie = anomalie,
                    Assenza = assenze.GetValueOrDefault(d.Id),
                    OreSvolte = ore[d.Id].Where(t => t.Stato == StatoTurnoRiepilogo.Svolto).Sum(t => t.Ore),
                    OreAssegnate = ore[d.Id].Sum(t => t.Ore)
                };
            }).ToArray();
            return new TeamCapogruppoDTO
            {
                Nome = team.Nome,
                Capogruppo = team.Capogruppo.Utente.NomeCompleto,
                Oggi = qry.Oggi,
                Membri = membri
            };
        }
    }
}
