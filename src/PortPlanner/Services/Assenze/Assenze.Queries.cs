using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;

namespace PortPlanner.Services.Assenze
{
    // Intervallo inclusivo per cercare i turni assegnati a una persona.
    public class TurniCoinvoltiAssenzaQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
    }

    // Intervallo inclusivo per individuare i team con capogruppo assente.
    public class CapogruppiAssentiQuery
    {
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
    }

    public class CapogruppoAssenteDTO
    {
        public Guid TeamId { get; set; }
        public Guid CapogruppoId { get; set; }
        public DateOnly Data { get; set; }
    }

    public partial class AssenzeService
    {
        // Restituisce gli incarichi della persona nel periodo, compresi quelli passati ma svolti.
        public async Task<List<TurnoCoinvoltoAssenzaDTO>> Query(TurniCoinvoltiAssenzaQuery qry)
        {
            VerificaPeriodo(qry.Dal, qry.Al);
            var turni = await TurniDellaPersona(qry.DipendenteId, qry.Dal, qry.Al)
                .OrderBy(t => t.AssegnazioneTeam.Data)
                .ThenBy(t => t.AssegnazioneTeam.Slot)
                .ToListAsync();

            return turni.Select(InTurnoDTO).ToList();
        }

        // Restituisce un team e un giorno se il capogruppo ha un'assenza approvata e il team è assegnato.
        public async Task<List<CapogruppoAssenteDTO>> Query(CapogruppiAssentiQuery qry)
        {
            VerificaPeriodo(qry.Dal, qry.Al);

            var turniTeam = await _dbContext.AssegnazioniTeam
                .AsNoTracking()
                .Where(a => a.Data >= qry.Dal && a.Data <= qry.Al)
                .Select(a => new
                {
                    a.TeamId,
                    a.Team.CapogruppoId,
                    a.Data
                })
                .Distinct()
                .ToListAsync();

            var assenzeApprovate = await _dbContext.Assenze
                .AsNoTracking()
                .Where(a => a.Stato == StatoAssenza.Approvata
                    && a.Dal <= qry.Al
                    && a.Al >= qry.Dal)
                .Select(a => new
                {
                    a.DipendenteId,
                    a.Dal,
                    a.Al
                })
                .ToListAsync();

            return turniTeam
                .Where(t => assenzeApprovate.Any(a =>
                    a.DipendenteId == t.CapogruppoId
                    && a.Dal <= t.Data
                    && a.Al >= t.Data))
                .Select(t => new CapogruppoAssenteDTO
                {
                    TeamId = t.TeamId,
                    CapogruppoId = t.CapogruppoId,
                    Data = t.Data
                })
                .OrderBy(t => t.Data)
                .ThenBy(t => t.TeamId)
                .ToList();
        }
    }
}
