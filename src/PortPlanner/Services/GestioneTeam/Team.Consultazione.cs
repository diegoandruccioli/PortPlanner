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
    public record TeamCapogruppoQuery(Guid TeamId, Guid CapogruppoId, DateOnly Oggi, DateTimeOffset Istante);

    public record TeamCapogruppoDTO(string Nome, string Capogruppo, DateOnly Oggi, IReadOnlyList<MembroTeamCapogruppoDTO> Membri);

    public record MembroTeamCapogruppoDTO(string Nome, bool IsCapogruppo, Ruolo RuoloPrincipale,
        IReadOnlyList<RuoloMembroTeamDTO> Ruoli, IReadOnlyList<string> Anomalie, AssenzaDelGiornoDTO Assenza,
        int OreSvolte, int OreAssegnate);

    public record RuoloMembroTeamDTO(Ruolo Ruolo, PatenteRuoloDTO Patente);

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
            var assenze = (await _assenze.Query(new AssenzeDelGiornoQuery { Data = qry.Oggi, Dipendenti = dipendenti }))
                .ToDictionary(a => a.DipendenteId);
            var ore = await _turni.RiepilogoOre(dipendenti, qry.Oggi.InizioSettimana(), qry.Oggi.FineSettimana(), qry.Istante);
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
                    .Select(r => new RuoloMembroTeamDTO(r, PianificazioneService.PatentePer(d, r, qry.Oggi)))
                    .ToArray();
                var anomalie = d.AnomalieAnagraficheAl(qry.Oggi)
                    .Union(ruoliInTurno[d.Id].SelectMany(r => d.AnomalieDiTurno(r, qry.Oggi))).ToArray();
                return new MembroTeamCapogruppoDTO(d.Utente.NomeCompleto, d.Id == qry.CapogruppoId, d.RuoloPrincipale,
                    ruoli, anomalie, assenze.GetValueOrDefault(d.Id),
                    ore[d.Id].Where(t => t.Stato == StatoTurnoRiepilogo.Svolto).Sum(t => t.Ore), ore[d.Id].Sum(t => t.Ore));
            }).ToArray();
            return new TeamCapogruppoDTO(team.Nome, team.Capogruppo.Utente.NomeCompleto, qry.Oggi, membri);
        }
    }
}
