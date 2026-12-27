using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas
{
    // La pagina 2.1, uguale per supervisore e capogruppo.
    public class GestioneSlotViewModel
    {
        public GestioneSlotDTO Dettaglio { get; set; }

        // Solo per il capogruppo: si torna alla Gestione barca.
        public bool DallaGestioneBarca { get; set; }

        public void SetSlot(GestioneSlotDTO dettaglio) => Dettaglio = dettaglio;
    }
}
