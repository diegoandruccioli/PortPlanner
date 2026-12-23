using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas
{
    // Il contenuto del pannello laterale: i candidati per un ruolo.
    public class CandidatiViewModel
    {
        public string TeamNome { get; set; }
        public Ruolo Ruolo { get; set; }

        // Se si sta sostituendo qualcuno il pulsante dice "Scegli".
        public bool Sostituzione { get; set; }

        // Vero da "Richiedi dipendenti da altri team": si vedono solo loro, altrimenti solo i membri del team.
        public bool AltriTeam { get; set; }

        public CandidatiSlotDTO Candidati { get; set; }
    }
}
