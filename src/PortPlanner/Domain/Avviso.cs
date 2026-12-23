using System;
using PortPlanner.Services.Shared;

namespace PortPlanner.Domain
{
    // Un messaggio informativo destinato al capogruppo.
    public class Avviso
    {
        public Guid Id { get; set; }
        public Guid CapogruppoId { get; set; }
        public Dipendente Capogruppo { get; set; }
        public TipoAvvisoInformativo Tipo { get; set; }
        public string Titolo { get; set; }
        public string Dettaglio { get; set; }
        public string Mittente { get; set; }
        public string Link { get; set; }
        public bool Letto { get; set; }
        public Guid? DecisioneRichiestaId { get; set; }
        public DateTimeOffset Data { get; set; }
    }
}
