using System;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas
{
    public class RimuoviPersonaViewModel : SlotViewModel
    {
        public Guid DipendenteId { get; set; }

        public RimuoviPersonaCommand ToRimuoviPersonaCommand() => new()
        {
            BarcaId = BarcaId,
            Data = Data,
            Slot = Slot,
            TeamAttualeId = TeamAttualeId,
            DipendenteId = DipendenteId
        };
    }
}
