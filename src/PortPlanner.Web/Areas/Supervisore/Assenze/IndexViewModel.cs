using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Assenze;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore.Assenze
{
    // Modello della pagina Assenze del supervisore.
    public class IndexViewModel
    {
        [Display(Name = "Anno")]
        public int? Anno { get; set; }

        [Display(Name = "Mese")]
        public int? Mese { get; set; }

        [Display(Name = "Scheda")]
        public string Tab { get; set; }

        [IgnoreUnbind]
        public CalendarioAssenzeMeseDTO Calendario { get; set; } = new();
        [IgnoreUnbind]
        public List<RichiestaAssenzaInAttesaDTO> Richieste { get; set; } = new();
        [IgnoreUnbind]
        public List<RigaCalendarioAssenzaDTO> Dipendenti { get; set; } = new();
        [IgnoreUnbind]
        public DateOnly Oggi { get; set; }

        // I valori arrivano dall'indirizzo: quelli mancanti o non ammessi tornano al predefinito.
        public CalendarioAssenzeMeseQuery ToCalendarioAssenzeMeseQuery(DateOnly oggi)
        {
            Anno ??= oggi.Year;
            if (Mese is not (>= 1 and <= 12))
                Mese = oggi.Month;
            Tab = string.Equals(Tab, "richieste", StringComparison.OrdinalIgnoreCase) ? "richieste" : "calendario";

            return new CalendarioAssenzeMeseQuery
            {
                Anno = Anno.Value,
                Mese = Mese.Value
            };
        }

        public void SetAssenze(CalendarioAssenzeMeseDTO calendario, List<RichiestaAssenzaInAttesaDTO> richieste, DateOnly oggi)
        {
            Calendario = calendario;
            Richieste = richieste;
            Dipendenti = calendario.Persone;
            Oggi = oggi;
        }
    }
}
