using System;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas
{
    public class RichiediDipendenteViewModel : SlotViewModel
    {
        public Guid DipendenteId { get; set; }
        public Ruolo Ruolo { get; set; }

        public RichiediDipendenteCommand ToRichiediDipendenteCommand() => new()
        {
            BarcaId = BarcaId,
            Data = Data,
            Slot = Slot,
            TeamAttualeId = TeamAttualeId,
            DipendenteId = DipendenteId,
            Ruolo = Ruolo
        };
    }
}
