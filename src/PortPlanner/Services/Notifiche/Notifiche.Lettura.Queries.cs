using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Notifiche
{
    // Parametri per elencare le notifiche di un destinatario.
    public class NotificheQuery
    {
        public Guid DipendenteId { get; set; }
        public bool SoloNonLetti { get; set; }
        public TurniDipendenteDTO Turni { get; set; }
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
        public DateTimeOffset? PreavvisoFinoAl { get; set; }
        public DateTimeOffset Data { get; set; }
    }

    public class ContaNotificheNonLetteQuery
    {
        public Guid DipendenteId { get; set; }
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

            var elenco = await notifiche.AsNoTracking().OrderByDescending(n => n.Data).ToListAsync();

            // Usa i turni personali già caricati per la pagina, senza rileggere il database per ogni notifica.
            var scadenze = new Dictionary<(Guid Barca, DateOnly Giorno, Slot Slot, DateTimeOffset Istante), DateTimeOffset>();
            if (query.Turni?.DipendenteId == query.DipendenteId)
            {
                foreach (var giorno in query.Turni.Giorni)
                {
                    foreach (var turno in giorno.Turni)
                    {
                        if (turno.PreavvisoFinoAl is { } fine && turno.AssegnatoIl is { } istante)
                            scadenze[(turno.BarcaId, giorno.Data, turno.Slot, istante)] = fine;
                    }
                }
            }

            return elenco.Select(n =>
            {
                var dto = InDTO(n);
                if (n.Tipo is TipoNotifica.NuovoTurno or TipoNotifica.AggiuntaAdAltroTeamPerSlot
                    && n.BarcaTurnoId is { } barca && n.GiornoTurno is { } giorno && n.SlotTurno is { } slot
                    && scadenze.TryGetValue((barca, giorno, slot, n.Data), out var fine))
                    dto.PreavvisoFinoAl = fine;
                return dto;
            }).ToList();
        }

        public Task<int> Query(ContaNotificheNonLetteQuery qry) =>
            _dbContext.Notifiche.CountAsync(n => n.DipendenteId == qry.DipendenteId && n.Letto == false);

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
