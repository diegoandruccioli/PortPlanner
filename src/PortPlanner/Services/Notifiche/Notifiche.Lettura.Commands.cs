using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Notifiche
{
    public class SegnaNotificaLettaCommand
    {
        public Guid NotificaId { get; set; }
        public Guid DipendenteId { get; set; }
    }

    public class SegnaTutteNotificheLetteCommand
    {
        public Guid DipendenteId { get; set; }
    }

    public class RipristinaNotificheNonLetteCommand
    {
        public Guid DipendenteId { get; set; }
        public IReadOnlyCollection<Guid> NotificaIds { get; set; }
    }

    public partial class NotificheService
    {
        public async Task Handle(SegnaNotificaLettaCommand cmd)
        {
            var notifica = await _dbContext.Notifiche
                .SingleOrDefaultAsync(n => n.Id == cmd.NotificaId && n.DipendenteId == cmd.DipendenteId)
                ?? throw new OperazioneNonConsentitaException("La notifica non esiste più.");
            notifica.Letto = true;
            await _dbContext.SaveChangesAsync();
        }

        public async Task<List<Guid>> Handle(SegnaTutteNotificheLetteCommand cmd)
        {
            var notifiche = await _dbContext.Notifiche
                .Where(n => n.DipendenteId == cmd.DipendenteId && n.Letto == false)
                .ToListAsync();
            foreach (var notifica in notifiche)
                notifica.Letto = true;
            await _dbContext.SaveChangesAsync();
            return notifiche.Select(n => n.Id).ToList();
        }

        // Ripristina come non lette le notifiche dello snapshot solo se corrispondono allo stato attuale.
        public async Task Handle(RipristinaNotificheNonLetteCommand cmd)
        {
            if (cmd.NotificaIds == null || cmd.NotificaIds.Count == 0)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            var distinctIds = cmd.NotificaIds.Distinct().ToList();
            var notifiche = await _dbContext.Notifiche
                .Where(n => n.DipendenteId == cmd.DipendenteId && distinctIds.Contains(n.Id))
                .ToListAsync();
            var esistonoAltriNonLetti = await _dbContext.Notifiche
                .AnyAsync(n => n.DipendenteId == cmd.DipendenteId && n.Letto == false);
            if (notifiche.Count != distinctIds.Count || notifiche.Any(n => !n.Letto) || esistonoAltriNonLetti)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            foreach (var notifica in notifiche)
                notifica.Letto = false;
            await _dbContext.SaveChangesAsync();
        }
    }
}
