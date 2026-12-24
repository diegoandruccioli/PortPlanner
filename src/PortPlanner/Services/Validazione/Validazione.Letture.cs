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
        private async Task<Dictionary<Guid, HashSet<DateOnly>>> GiorniDisponibili(List<Guid> ids) =>
            (await _dbContext.DisponibilitaGiorni.AsNoTracking()
                .Where(d => ids.Contains(d.DipendenteId) && d.Disponibile)
                .Select(d => new { d.DipendenteId, d.Data })
                .ToListAsync())
            .GroupBy(d => d.DipendenteId)
            .ToDictionary(g => g.Key, g => g.Select(d => d.Data).ToHashSet());

        // Solo per i chiamati serve la disponibilità: per gli altri si salta la lettura.
        private async Task<Dictionary<Guid, HashSet<DateOnly>>> GiorniDisponibiliDeiChiamati(
            Dictionary<Guid, DatiContratto> contratti) =>
            await GiorniDisponibili(contratti.Where(c => c.Value.Tipo == TipoContratto.AChiamata).Select(c => c.Key).ToList());

        // Periodo del contratto e assenze approvate che toccano il periodo indicato.
        private async Task<Dictionary<Guid, ValiditaPersona>> Validita(List<Guid> ids, DateOnly dal, DateOnly al)
        {
            var contratti = await _dbContext.Dipendenti.AsNoTracking()
                .Where(d => ids.Contains(d.Id))
                .Select(d => new { d.Id, d.DataInizioContratto, d.DataFineContratto })
                .ToListAsync();

            var assenze = (await _dbContext.Assenze.AsNoTracking()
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

        private async Task<ValiditaPersona> Validita(Guid dipendenteId, DateOnly data) =>
            (await Validita(new List<Guid> { dipendenteId }, data, data))[dipendenteId];
    }
}
