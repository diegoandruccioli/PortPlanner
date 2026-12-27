using System;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Shared;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    public class SceltaBarcaViewModel
    {
        public Guid BarcaId { get; set; }
        public string Versione { get; set; }
        public DateOnly Data { get; set; }
        public Slot? Slot { get; set; }

        public ScegliSlotBarcaCommand ToScegliSlotBarcaCommand(Guid teamId, Guid capogruppoId, DateTimeOffset istante) => new()
        {
            BarcaId = BarcaId,
            Versione = Versione,
            Data = Data,
            Slot = Slot.Value,
            TeamId = teamId,
            CapogruppoId = capogruppoId,
            Oggi = Orologio.OggiAl(istante),
            Istante = istante
        };
    }
}
