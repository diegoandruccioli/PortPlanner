using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Services
{
    public partial class PortPlannerDbContext
    {
        internal async Task ScollegaRichiesteDaAssegnazioni(IEnumerable<AssegnazionePersona> assegnazioni)
        {
            var perId = assegnazioni.ToDictionary(a => a.Id);
            if (perId.Count == 0)
                return;

            var richieste = await Richieste
                .Where(r => r.AssegnazionePersonaId.HasValue && perId.Keys.Contains(r.AssegnazionePersonaId.Value))
                .ToListAsync();
            foreach (var richiesta in richieste)
            {
                // Il comando può aver già scollegato la richiesta nel tracker, prima del salvataggio comune.
                if (richiesta.AssegnazionePersonaId is System.Guid id && perId.TryGetValue(id, out var assegnazione))
                    richiesta.ScollegaAssegnazione(assegnazione.DipendenteId);
            }
        }

        public DbSet<Richiesta> Richieste { get; set; }
    }
}
