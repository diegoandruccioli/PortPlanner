using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Notifiche
{
    public partial class NotificheService
    {
        public async Task SegnaComeLetto(Guid notificaId, Guid dipendenteId)
        {
            var notifica = await _dbContext.Notifiche
                .SingleOrDefaultAsync(n => n.Id == notificaId && n.DipendenteId == dipendenteId)
                ?? throw new OperazioneNonConsentitaException("La notifica non esiste più.");
            notifica.Letto = true;
            await _dbContext.SaveChangesAsync();
        }

        public async Task<List<Guid>> SegnaTuttiComeLetti(Guid dipendenteId)
        {
            var notifiche = await _dbContext.Notifiche
                .Where(n => n.DipendenteId == dipendenteId && n.Letto == false)
                .ToListAsync();
            foreach (var notifica in notifiche)
                notifica.Letto = true;
            await _dbContext.SaveChangesAsync();
            return notifiche.Select(n => n.Id).ToList();
        }

        // Ripristina come non lette le notifiche dello snapshot solo se corrispondono allo stato attuale.
        public async Task RipristinaNonLetti(Guid dipendenteId, IReadOnlyCollection<Guid> notificaIds)
        {
            if (notificaIds == null || notificaIds.Count == 0)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            var distinctIds = notificaIds.Distinct().ToList();
            var notifiche = await _dbContext.Notifiche
                .Where(n => n.DipendenteId == dipendenteId && distinctIds.Contains(n.Id))
                .ToListAsync();
            var esistonoAltriNonLetti = await _dbContext.Notifiche
                .AnyAsync(n => n.DipendenteId == dipendenteId && n.Letto == false);
            if (notifiche.Count != distinctIds.Count || notifiche.Any(n => !n.Letto) || esistonoAltriNonLetti)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            foreach (var notifica in notifiche)
                notifica.Letto = false;
            await _dbContext.SaveChangesAsync();
        }
    }
}
