using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Anagrafica;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class ConfermaEliminazioneViewModel
    {
        public AnteprimaEliminazioneDTO Anteprima { get; set; }

        [Display(Name = "Pagina di ritorno")]
        public string Ritorno { get; set; }

        public void SetAnteprima(AnteprimaEliminazioneDTO anteprima, string ritorno)
        {
            Anteprima = anteprima;
            Ritorno = ritorno;
        }
    }
}
