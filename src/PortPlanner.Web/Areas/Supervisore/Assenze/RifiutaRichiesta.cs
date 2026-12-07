using System;

namespace PortPlanner.Web.Areas.Supervisore.Assenze
{
    // Contiene l'identificativo della richiesta e il motivo facoltativo del rifiuto.
    public class RifiutaRichiesta
    {
        public Guid AssenzaId { get; set; }
        public string Motivo { get; set; }
    }
}
