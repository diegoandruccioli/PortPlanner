using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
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

        public Task<int> ContaNonLetti(Guid dipendenteId) =>
            _dbContext.Notifiche.CountAsync(n => n.DipendenteId == dipendenteId && n.Letto == false);
    }
}
