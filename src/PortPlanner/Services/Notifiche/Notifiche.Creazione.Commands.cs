using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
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

    public partial class NotificheService
    {
        public async Task<NotificaDTO> Handle(CreaNotificaCommand cmd)
        {
            var notifica = Prepara(cmd);
            if (await _dbContext.Dipendenti.AnyAsync(d => d.Id == cmd.DipendenteId) == false)
                throw new OperazioneNonConsentitaException("Il destinatario non è un dipendente.");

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

        internal static Dictionary<Guid, List<Guid>> RegistraNotifiche(IEnumerable<Notifica> notifiche, out List<Guid> ids)
        {
            ids = new List<Guid>();
            var perDipendente = new Dictionary<Guid, List<Guid>>();
            foreach (var notifica in notifiche)
                RegistraNotifica(ids, perDipendente, notifica.DipendenteId, notifica.Id);
            return perDipendente;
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
    }
}
