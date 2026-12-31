using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Avvisi
{
    public partial class AvvisiService
    {
        public async Task SegnaComeLetto(Guid avvisoId, Guid capogruppoId)
        {
            var avviso = await _dbContext.Avvisi
                .SingleOrDefaultAsync(a => a.Id == avvisoId && a.CapogruppoId == capogruppoId)
                ?? throw new OperazioneNonConsentitaException("L'avviso non esiste più.");
            avviso.Letto = true;
            await _dbContext.SaveChangesAsync();
        }

        public async Task RipristinaNonLetti(Guid capogruppoId, IReadOnlyCollection<Guid> avvisoIds)
        {
            if (avvisoIds == null || avvisoIds.Count == 0)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            var distinctIds = avvisoIds.Distinct().ToList();
            var avvisi = await _dbContext.Avvisi
                .Where(a => a.CapogruppoId == capogruppoId && distinctIds.Contains(a.Id))
                .ToListAsync();
            var esistonoAltriNonLetti = await _dbContext.Avvisi
                .AnyAsync(a => a.CapogruppoId == capogruppoId && a.Letto == false);
            if (avvisi.Count != distinctIds.Count || avvisi.Any(a => !a.Letto) || esistonoAltriNonLetti)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            foreach (var avviso in avvisi)
                avviso.Letto = false;
            await _dbContext.SaveChangesAsync();
        }

        public async Task<List<Guid>> SegnaTuttiComeLetti(Guid capogruppoId)
        {
            var avvisi = await _dbContext.Avvisi
                .Where(a => a.CapogruppoId == capogruppoId && a.Letto == false)
                .ToListAsync();
            foreach (var avviso in avvisi)
                avviso.Letto = true;
            await _dbContext.SaveChangesAsync();
            return avvisi.Select(a => a.Id).ToList();
        }
    }
}
