using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Avvisi
{
    public partial class AvvisiService
    {
        internal static async Task<List<string>> ValutaVincoli(PortPlannerDbContext db,
            Guid dipendente, DateOnly data, Slot slot, DateTimeOffset istante)
        {
            var esito = await ValidazioneService.ValutaTurno(db, new ValutaTurnoQuery
            {
                DipendenteId = dipendente, Data = data, Slot = slot, Istante = istante
            });
            return esito.Avvisi.Select(a => a.Testo).ToList();
        }
    }
}
