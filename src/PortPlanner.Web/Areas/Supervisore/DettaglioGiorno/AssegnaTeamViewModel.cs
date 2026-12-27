using System;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class AssegnaTeamViewModel : SlotViewModel
    {
        public Guid TeamId { get; set; }

        public AssegnaTeamCommand ToAssegnaTeamCommand() => new()
        {
            BarcaId = BarcaId,
            Data = Data,
            Slot = Slot,
            TeamAttualeId = TeamAttualeId,
            TeamId = TeamId
        };
    }
}
