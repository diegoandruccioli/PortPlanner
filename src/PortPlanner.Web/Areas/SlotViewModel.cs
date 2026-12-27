using System;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas
{
    // Lo slot di una barca su cui agisce un'azione JSON, con il team che chi comanda ci vede.
    public class SlotViewModel
    {
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Guid? TeamAttualeId { get; set; }

        public RimuoviTeamCommand ToRimuoviTeamCommand() => new()
        {
            BarcaId = BarcaId,
            Data = Data,
            Slot = Slot,
            TeamAttualeId = TeamAttualeId
        };

        public BloccaSlotCommand ToBloccaSlotCommand() => new()
        {
            BarcaId = BarcaId,
            Data = Data,
            Slot = Slot,
            TeamAttualeId = TeamAttualeId
        };

        public SbloccaSlotCommand ToSbloccaSlotCommand() => new()
        {
            BarcaId = BarcaId,
            Data = Data,
            Slot = Slot,
            TeamAttualeId = TeamAttualeId
        };
    }
}
