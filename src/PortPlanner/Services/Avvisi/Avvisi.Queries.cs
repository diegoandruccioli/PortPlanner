using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace PortPlanner.Services.Avvisi
{
    // Parametri per elencare gli avvisi di un destinatario.
    public class AvvisiQuery
    {
        public Guid CapogruppoId { get; set; }
        public bool SoloNonLetti { get; set; }
    }

    // Elenca e conta gli avvisi del capogruppo.
    public partial class AvvisiService
    {
        public async Task<List<AvvisoDTO>> Query(AvvisiQuery query)
        {
            var avvisi = _dbContext.Avvisi
                .Where(a => a.CapogruppoId == query.CapogruppoId);
            if (query.SoloNonLetti)
                avvisi = avvisi.Where(a => a.Letto == false);

            return await avvisi
                .OrderByDescending(a => a.Data)
                .Select(a => new AvvisoDTO
                {
                    Id = a.Id,
                    CapogruppoId = a.CapogruppoId,
                    Tipo = a.Tipo,
                    Titolo = a.Titolo,
                    Dettaglio = a.Dettaglio,
                    Mittente = a.Mittente,
                    Link = a.Link,
                    Letto = a.Letto,
                    Data = a.Data
                })
                .ToListAsync();
        }

        public Task<int> ContaNonLetti(Guid capogruppoId) =>
            _dbContext.Avvisi.CountAsync(a => a.CapogruppoId == capogruppoId && a.Letto == false);
    }
}
