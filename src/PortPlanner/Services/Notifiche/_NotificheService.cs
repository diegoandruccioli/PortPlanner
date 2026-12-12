using System;
using System.Collections.Generic;
using System.Globalization;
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
        private static readonly CultureInfo CulturaItaliana = CultureInfo.GetCultureInfo("it-IT");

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

        internal static Notifica PreparaTurnoRimosso(Guid dipendenteId, DateOnly data, Slot slot, string barca,
            string sito, DateTimeOffset istante)
        {
            var giorno = data.ToString("ddd d MMM", CulturaItaliana);
            giorno = char.ToUpper(giorno[0], CulturaItaliana) + giorno[1..];
            var dettaglio = $"{giorno} · {slot.OraInizio()} – {slot.OraFine()} · {barca} · {sito} · è stato annullato";
            var notifica = Prepara(new CreaNotificaCommand
            {
                DipendenteId = dipendenteId,
                Tipo = TipoNotifica.TurnoRimosso,
                Titolo = "Turno tolto",
                Dettaglio = dettaglio,
                Link = "/Dipendente/Turni",
                Data = istante
            });
            notifica.Id = Guid.NewGuid();
            return notifica;
        }

        internal static Notifica PreparaNuovoTurno(Guid dipendenteId, DateTimeOffset istante)
        {
            var notifica = Prepara(new CreaNotificaCommand
            {
                DipendenteId = dipendenteId,
                Tipo = TipoNotifica.NuovoTurno,
                Titolo = "Nuovo turno assegnato",
                Dettaglio = "È stato assegnato un nuovo turno.",
                Link = "/Dipendente/Turni",
                Data = istante
            });
            notifica.Id = Guid.NewGuid();
            return notifica;
        }

        internal static Notifica PreparaTurnoRipristinato(Guid dipendenteId, DateTimeOffset istante)
        {
            var notifica = Prepara(new CreaNotificaCommand
            {
                DipendenteId = dipendenteId,
                Tipo = TipoNotifica.NuovoTurno,
                Titolo = "Nuovo turno assegnato",
                Dettaglio = "Turno ripristinato dopo annullamento",
                Link = "/Dipendente/Turni",
                Data = istante
            });
            notifica.Id = Guid.NewGuid();
            return notifica;
        }

        internal static void RegistraNotifica(List<Guid> notificaIds,
            Dictionary<Guid, List<Guid>> notifichePerDipendente, Guid dipendenteId, Guid notificaId)
        {
            notificaIds.Add(notificaId);
            if (!notifichePerDipendente.TryGetValue(dipendenteId, out var ids))
            {
                ids = new List<Guid>();
                notifichePerDipendente.Add(dipendenteId, ids);
            }
            ids.Add(notificaId);
        }

        internal static async Task<List<Notifica>> PreparaAnnullamentoTurni(PortPlannerDbContext dbContext,
            List<Guid> notificaIds, List<Guid> dipendenteIds, DateOnly data, Slot slot, string barca, string sito,
            DateTimeOffset istante)
        {
            if (notificaIds == null || notificaIds.Count == 0 || dipendenteIds.Count == 0)
                return new List<Notifica>();

            var notifiche = await dbContext.Notifiche
                .Where(n => notificaIds.Contains(n.Id)
                    && dipendenteIds.Contains(n.DipendenteId)
                    && (n.Tipo == TipoNotifica.TurnoRimosso || n.Tipo == TipoNotifica.NuovoTurno))
                .ToListAsync();
            var modificate = new List<Notifica>();
            foreach (var notifica in notifiche)
            {
                modificate.Add(notifica);
                if (!notifica.Letto)
                {
                    dbContext.Notifiche.Remove(notifica);
                    continue;
                }

                var correzione = notifica.Tipo == TipoNotifica.TurnoRimosso
                    ? PreparaTurnoRipristinato(notifica.DipendenteId, istante)
                    : PreparaTurnoRimosso(notifica.DipendenteId, data, slot, barca, sito, istante);
                dbContext.Notifiche.Add(correzione);
                modificate.Add(correzione);
            }

            return modificate;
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
