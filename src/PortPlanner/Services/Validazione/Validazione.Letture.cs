using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Validazione
{
    // Le letture che servono alle regole dei chiamati e agli avvisi forti.
    public partial class ValidazioneService
    {
        // I giorni in cui la persona ha dichiarato di essere disponibile. Chi non ha righe, o le ha spente,
        // non compare con quel giorno.
        private static async Task<Dictionary<Guid, HashSet<DateOnly>>> GiorniDisponibili(PortPlannerDbContext db, List<Guid> ids) =>
            (await db.DisponibilitaGiorni.AsNoTracking()
                .Where(d => ids.Contains(d.DipendenteId) && d.Disponibile)
                .Select(d => new { d.DipendenteId, d.Data })
                .ToListAsync())
            .GroupBy(d => d.DipendenteId)
            .ToDictionary(g => g.Key, g => g.Select(d => d.Data).ToHashSet());

        // Solo per i chiamati serve la disponibilità: per gli altri si salta la lettura.
        private static async Task<Dictionary<Guid, HashSet<DateOnly>>> GiorniDisponibiliDeiChiamati(PortPlannerDbContext db,
            Dictionary<Guid, DatiContratto> contratti) =>
            await GiorniDisponibili(db, contratti.Where(c => c.Value.Tipo == TipoContratto.AChiamata).Select(c => c.Key).ToList());

        // Periodo del contratto e assenze approvate che toccano il periodo indicato.
        private static async Task<Dictionary<Guid, ValiditaPersona>> Validita(PortPlannerDbContext db, List<Guid> ids, DateOnly dal, DateOnly al)
        {
            var contratti = await db.Dipendenti.AsNoTracking()
                .Where(d => ids.Contains(d.Id))
                .Select(d => new { d.Id, d.DataInizioContratto, d.DataFineContratto })
                .ToListAsync();

            var assenze = (await db.Assenze.AsNoTracking()
                    .Where(a => ids.Contains(a.DipendenteId) && a.Stato == StatoAssenza.Approvata
                        && a.Dal <= al && a.Al >= dal)
                    .Select(a => new AssenzaDelGiornoDTO { DipendenteId = a.DipendenteId, Tipo = a.Tipo, Dal = a.Dal, Al = a.Al })
                    .ToListAsync())
                .ToLookup(a => a.DipendenteId);

            return contratti.ToDictionary(c => c.Id,
                c => new ValiditaPersona
                {
                    Inizio = c.DataInizioContratto,
                    Fine = c.DataFineContratto,
                    Assenze = assenze[c.Id].ToList()
                });
        }

        private static async Task<ValiditaPersona> Validita(PortPlannerDbContext db, Guid dipendenteId, DateOnly data) =>
            (await Validita(db, new List<Guid> { dipendenteId }, data, data))[dipendenteId];
    }
}
