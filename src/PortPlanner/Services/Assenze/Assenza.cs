using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Assenze
{
    // Un'assenza registra il periodo, il tipo e l'esito della richiesta o della registrazione.
    public class Assenza
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }

        public Guid DipendenteId { get; set; }
        public Dipendente Dipendente { get; set; }

        public TipoAssenza Tipo { get; set; }

        // Il periodo è espresso in giorni interi e comprende sia Dal sia Al.
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }

        // Il motivo fornito da chi richiede o registra l'assenza è facoltativo.
        public string Motivo { get; set; }

        // La malattia viene registrata direttamente nello stato Approvata.
        public StatoAssenza Stato { get; set; }

        // Il motivo del rifiuto è facoltativo.
        public string MotivoRifiuto { get; set; }

        // Decisore e istante vengono conservati quando l'assenza è approvata o rifiutata.
        public Guid? DecisoreId { get; set; }
        public Utente Decisore { get; set; }

        public DateTimeOffset? DecisaIl { get; set; }

        // Una sola assenza per persona. La malattia può stare sopra ferie o permesso, e in quel caso vale lei.
        internal static async Task<List<AssenzaDelGiornoDTO>> DelGiorno(PortPlannerDbContext db, AssenzeDelGiornoQuery qry)
        {
            var query = db.Assenze
                .AsNoTracking()
                .Where(a => a.Stato == StatoAssenza.Approvata && a.Dal <= qry.Data && a.Al >= qry.Data);
            if (qry.Dipendenti != null)
                query = query.Where(a => qry.Dipendenti.Contains(a.DipendenteId));

            var assenze = await query
                .Select(a => new AssenzaDelGiornoDTO { DipendenteId = a.DipendenteId, Tipo = a.Tipo, Dal = a.Dal, Al = a.Al })
                .ToListAsync();

            return AssenzeService.UnaPerPersona(assenze);
        }

        // Restituisce un team, un sito e un giorno se il capogruppo ha un'assenza approvata e il team è assegnato.
        internal static async Task<List<CapogruppoAssenteDTO>> CapogruppiAssenti(PortPlannerDbContext db, CapogruppiAssentiQuery qry)
        {
            AssenzeService.VerificaPeriodo(qry.Dal, qry.Al);

            var turniTeam = await db.AssegnazioniTeam
                .AsNoTracking()
                .Where(a => a.Data >= qry.Dal && a.Data <= qry.Al && a.Team.DataArchiviazione == null)
                .Select(a => new
                {
                    a.TeamId,
                    TeamNome = a.Team.Nome,
                    a.Team.CapogruppoId,
                    a.Data,
                    a.Barca.SitoId
                })
                .Distinct()
                .ToListAsync();

            var assenzeApprovate = await db.Assenze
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
                    TeamNome = t.TeamNome,
                    CapogruppoId = t.CapogruppoId.Value,
                    Data = t.Data,
                    SitoId = t.SitoId
                })
                .OrderBy(t => t.Data)
                .ThenBy(t => t.TeamId)
                .ThenBy(t => t.SitoId)
                .ToList();
        }
    }

    // Stati possibili per una richiesta di ferie o permesso e per una malattia registrata.
    public enum StatoAssenza
    {
        InAttesa,
        Approvata,
        Rifiutata
    }

    // Tipi di assenza gestiti dal dominio.
    public enum TipoAssenza
    {
        Ferie,
        Permesso,
        Malattia
    }
}
