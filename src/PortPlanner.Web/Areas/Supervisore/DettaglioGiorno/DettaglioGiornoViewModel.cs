using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class DettaglioGiornoViewModel
    {
        public DettaglioGiornoDTO Dettaglio { get; set; }

        public void SetDettaglio(DettaglioGiornoDTO dettaglio) => Dettaglio = dettaglio;
    }
}
