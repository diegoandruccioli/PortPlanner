using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PortPlanner.Domain;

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
                var assegnazione = perId[richiesta.AssegnazionePersonaId.Value];
                richiesta.ScollegaAssegnazione(assegnazione.DipendenteId);
            }
        }

        public DbSet<Richiesta> Richieste { get; set; }
    }
}
