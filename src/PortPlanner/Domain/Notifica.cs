using System;

namespace PortPlanner.Domain
{
    // Un messaggio informativo destinato al dipendente.
    public class Notifica
    {
        public Guid Id { get; set; }
        public Guid DipendenteId { get; set; }
        public Dipendente Dipendente { get; set; }
        public TipoNotifica Tipo { get; set; }
        public string Titolo { get; set; }
        public string Dettaglio { get; set; }
        public string Link { get; set; }
        public bool Letto { get; set; }
        public DateTimeOffset Data { get; set; }
    }
}
