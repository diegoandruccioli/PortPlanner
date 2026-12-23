using System;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Web.Areas.Supervisore.Assenze
{
    // Contiene gli stati restituiti dalla decisione da annullare.
    public class AnnullaDecisioneRichiesta
    {
        public Guid AssenzaId { get; set; }
        public StatoAssenza StatoPrima { get; set; }
        public StatoAssenza StatoDopo { get; set; }
    }
}
