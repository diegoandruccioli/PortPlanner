using System;
using System.Collections.Generic;
using System.Globalization;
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

    // Chi è assente in un giorno: contano solo le assenze approvate.
    public class AssenzeDelGiornoQuery
    {
        public DateOnly Data { get; set; }
    }

    // Come AssenzeDelGiornoQuery, per tutti i giorni di un periodo con una sola lettura.
    public class AssenzeDelPeriodoQuery
    {
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
    }

    public class AssenzaDelGiornoDTO
    {
        public Guid DipendenteId { get; set; }
        public TipoAssenza Tipo { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }

        // Il periodo come si legge nelle schermate: "18 nov", "18 – 20 nov" o "29 nov – 2 dic".
        public string Periodo
        {
            get
            {
                var italiano = CultureInfo.GetCultureInfo("it-IT");
                var fine = Al.ToString("d MMM", italiano);
                if (Dal == Al)
                    return fine;

                var stessoMese = Dal.Month == Al.Month && Dal.Year == Al.Year;

                return $"{Dal.ToString(stessoMese ? "%d" : "d MMM", italiano)} – {fine}";
            }
        }
    }

    public partial class AssenzeService
    {
        // Una sola assenza per persona. La malattia può stare sopra ferie o permesso, e in quel caso vale lei.
        public async Task<List<AssenzaDelGiornoDTO>> Query(AssenzeDelGiornoQuery qry)
        {
            var assenze = await _dbContext.Assenze
                .AsNoTracking()
                .Where(a => a.Stato == StatoAssenza.Approvata && a.Dal <= qry.Data && a.Al >= qry.Data)
                .Select(a => new AssenzaDelGiornoDTO { DipendenteId = a.DipendenteId, Tipo = a.Tipo, Dal = a.Dal, Al = a.Al })
                .ToListAsync();

            return UnaPerPersona(assenze);
        }

        // Una voce per ogni giorno del periodo, anche se vuota.
        public async Task<Dictionary<DateOnly, List<AssenzaDelGiornoDTO>>> Query(AssenzeDelPeriodoQuery qry)
        {
            var assenze = await _dbContext.Assenze
                .AsNoTracking()
                .Where(a => a.Stato == StatoAssenza.Approvata && a.Dal <= qry.Al && a.Al >= qry.Dal)
                .Select(a => new AssenzaDelGiornoDTO { DipendenteId = a.DipendenteId, Tipo = a.Tipo, Dal = a.Dal, Al = a.Al })
                .ToListAsync();

            return Enumerable.Range(0, qry.Al.DayNumber - qry.Dal.DayNumber + 1)
                .Select(i => qry.Dal.AddDays(i))
                .ToDictionary(giorno => giorno,
                    giorno => UnaPerPersona(assenze.Where(a => a.Dal <= giorno && a.Al >= giorno)));
        }

        // Se lo stesso giorno ne ha più di una vince la malattia, poi quella che finisce più tardi.
        private static List<AssenzaDelGiornoDTO> UnaPerPersona(IEnumerable<AssenzaDelGiornoDTO> assenze) =>
            assenze
                .GroupBy(a => a.DipendenteId)
                .Select(g => g.OrderByDescending(a => a.Tipo == TipoAssenza.Malattia).ThenByDescending(a => a.Al).First())
                .ToList();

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
                .Where(a => a.Data >= qry.Dal && a.Data <= qry.Al && a.Team.DataArchiviazione == null)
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
                    CapogruppoId = t.CapogruppoId.Value,
                    Data = t.Data
                })
                .OrderBy(t => t.Data)
                .ThenBy(t => t.TeamId)
                .ToList();
        }
    }
}
