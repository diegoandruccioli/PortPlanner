using System;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas
{
    public class SostituisciPersonaViewModel : SlotViewModel
    {
        public Guid EsceId { get; set; }
        public Guid EntraId { get; set; }

        public SostituisciPersonaCommand ToSostituisciPersonaCommand() => new()
        {
            BarcaId = BarcaId,
            Data = Data,
            Slot = Slot,
            TeamAttualeId = TeamAttualeId,
            EsceId = EsceId,
            EntraId = EntraId
        };
    }
}
