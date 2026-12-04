using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Notifiche
{
    // Comando per creare una notifica personale destinata a un dipendente.
    public class CreaNotificaCommand
    {
        public Guid DipendenteId { get; set; }
        public TipoNotifica Tipo { get; set; }
        public string Titolo { get; set; }
        public string Dettaglio { get; set; }
        public string Link { get; set; }
        public DateTimeOffset Data { get; set; }
    }

    // Dati della notifica esposti dai servizi.
    public class NotificaDTO
    {
        public Guid Id { get; set; }
        public Guid DipendenteId { get; set; }
        public TipoNotifica Tipo { get; set; }
        public string Titolo { get; set; }
        public string Dettaglio { get; set; }
        public string Link { get; set; }
        public bool Letto { get; set; }
        public DateTimeOffset Data { get; set; }
    }

    // Gestisce le notifiche personali dei dipendenti.
    public partial class NotificheService
    {
        private readonly PortPlannerDbContext _dbContext;

        public NotificheService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<NotificaDTO> Handle(CreaNotificaCommand cmd)
        {
            var notifica = Prepara(cmd);
            if (await _dbContext.Dipendenti.AnyAsync(d => d.Id == cmd.DipendenteId) == false)
                throw new InvalidOperationException("Il destinatario non è un dipendente.");

            _dbContext.Notifiche.Add(notifica);
            await _dbContext.SaveChangesAsync();
            return InDTO(notifica);
        }

        // Prepara una notifica validata così altri servizi possono salvarla nella stessa transazione.
        internal static Notifica Prepara(CreaNotificaCommand cmd)
        {
            ValidazioneMessaggio.Verifica(cmd.Titolo, cmd.Dettaglio, cmd.Link, cmd.Tipo);
            return new Notifica
            {
                DipendenteId = cmd.DipendenteId,
                Tipo = cmd.Tipo,
                Titolo = cmd.Titolo,
                Dettaglio = cmd.Dettaglio,
                Link = cmd.Link,
                Letto = false,
                Data = cmd.Data
            };
        }

        public async Task SegnaComeLetto(Guid notificaId, Guid dipendenteId)
        {
            var notifica = await _dbContext.Notifiche
                .SingleAsync(n => n.Id == notificaId && n.DipendenteId == dipendenteId);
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
                throw new InvalidOperationException("L'annullamento non è più disponibile.");

            var distinctIds = notificaIds.Distinct().ToList();
            var notifiche = await _dbContext.Notifiche
                .Where(n => n.DipendenteId == dipendenteId && distinctIds.Contains(n.Id))
                .ToListAsync();
            var esistonoAltriNonLetti = await _dbContext.Notifiche
                .AnyAsync(n => n.DipendenteId == dipendenteId && n.Letto == false);
            if (notifiche.Count != distinctIds.Count || notifiche.Any(n => !n.Letto) || esistonoAltriNonLetti)
                throw new InvalidOperationException("L'annullamento non è più disponibile.");

            foreach (var notifica in notifiche)
                notifica.Letto = false;
            await _dbContext.SaveChangesAsync();
        }

        internal static NotificaDTO InDTO(Notifica notifica) => new()
        {
            Id = notifica.Id,
            DipendenteId = notifica.DipendenteId,
            Tipo = notifica.Tipo,
            Titolo = notifica.Titolo,
            Dettaglio = notifica.Dettaglio,
            Link = notifica.Link,
            Letto = notifica.Letto,
            Data = notifica.Data
        };
    }
}
