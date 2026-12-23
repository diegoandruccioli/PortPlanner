using System;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Web.Areas.Dipendente.Assenze
{
    // Dati giornalieri del form di richiesta, compreso il conteggio dei turni coinvolti.
    public class RichiediAssenzaViewModel
    {
        [Required]
        public TipoAssenza? Tipo { get; set; }

        [Required]
        public DateOnly? Dal { get; set; }

        [Required]
        public DateOnly? Al { get; set; }

        public string Motivo { get; set; } = string.Empty;
        public int TurniCoinvolti { get; set; }
    }
}
