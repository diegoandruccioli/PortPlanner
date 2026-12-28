using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.GestioneTeam
{
    internal readonly record struct ChiaveSlot(Guid BarcaId, DateOnly Data, Slot Slot);

    public sealed partial class TeamMutationGate
    {
        internal Task SalvaSlot(PortPlannerDbContext db, ChiaveSlot slot) =>
            SalvaSlot(new[] { slot }, () => db.SaveChangesAsync());

        // Chi chiama detiene il gate. La versione sale anche se il salvataggio fallisce.
        internal async Task SalvaSlot(IEnumerable<ChiaveSlot> slot, Func<Task> salva)
        {
            var chiavi = slot.Distinct().ToArray();
            try
            {
                await salva();
            }
            finally
            {
                foreach (var chiave in chiavi)
                    RegistraMutazioneSlot(chiave);
            }
        }
    }
}
