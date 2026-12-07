using System;

namespace PortPlanner.Web.Areas.Supervisore.Assenze
{
    // Contiene i dati della malattia senza consentire al client di scegliere decisore o istante.
    public class RegistraMalattiaRichiesta
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
        public string Motivo { get; set; }
    }
}
