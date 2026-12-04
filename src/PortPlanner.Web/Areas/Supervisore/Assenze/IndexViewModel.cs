using System;
using System.Collections.Generic;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Web.Areas.Supervisore.Assenze
{
    // Modello della pagina Assenze del supervisore.
    public class IndexViewModel
    {
        public string SchedaAttiva { get; set; } = "calendario";
        public CalendarioAssenzeMeseDTO Calendario { get; set; } = new();
        public List<RichiestaAssenzaInAttesaDTO> Richieste { get; set; } = new();
        public List<RigaCalendarioAssenzaDTO> Dipendenti { get; set; } = new();
        public DateOnly Oggi { get; set; }
    }
}

