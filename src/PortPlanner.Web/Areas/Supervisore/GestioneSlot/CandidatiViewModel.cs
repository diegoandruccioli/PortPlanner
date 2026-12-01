using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Il contenuto del pannello laterale: i candidati per un ruolo.
    public class CandidatiViewModel
    {
        public string TeamNome { get; set; }
        public Ruolo Ruolo { get; set; }

        // Se si sta sostituendo qualcuno il pulsante dice "Scegli".
        public bool Sostituzione { get; set; }

        public CandidatiSlotDTO Candidati { get; set; }
    }
}
