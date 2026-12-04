using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas
{
    // Le sezioni per ruolo della 2.1, uguali per supervisore e capogruppo.
    public class SezioniSlotViewModel
    {
        public GestioneSlotDTO Slot { get; set; }

        // Se falso non compaiono Aggiungi, Sostituisci e la X.
        public bool Modificabile { get; set; }
    }
}
