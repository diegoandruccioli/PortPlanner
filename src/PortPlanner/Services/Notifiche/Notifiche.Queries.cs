using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace PortPlanner.Services.Notifiche
{
    // Parametri per elencare le notifiche di un destinatario.
    public class NotificheQuery
    {
        public Guid DipendenteId { get; set; }
        public bool SoloNonLetti { get; set; }
    }

    // Elenca e conta le notifiche del dipendente.
    public partial class NotificheService
    {
        public async Task<List<NotificaDTO>> Query(NotificheQuery query)
        {
            var notifiche = _dbContext.Notifiche
                .Where(n => n.DipendenteId == query.DipendenteId);
            if (query.SoloNonLetti)
                notifiche = notifiche.Where(n => n.Letto == false);

            return await notifiche
                .OrderByDescending(n => n.Data)
                .Select(n => new NotificaDTO
                {
                    Id = n.Id,
                    DipendenteId = n.DipendenteId,
                    Tipo = n.Tipo,
                    Titolo = n.Titolo,
                    Dettaglio = n.Dettaglio,
                    Link = n.Link,
                    Letto = n.Letto,
                    Data = n.Data
                })
                .ToListAsync();
        }

        public Task<int> ContaNonLetti(Guid dipendenteId) =>
            _dbContext.Notifiche.CountAsync(n => n.DipendenteId == dipendenteId && n.Letto == false);
    }
}
