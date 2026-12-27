using System;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Anagrafica;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class EliminazioneViewModel
    {
        [Display(Name = "Lavoratore")]
        public Guid Id { get; set; }

        [Display(Name = "Nuovo capogruppo")]
        public Guid? SostitutoId { get; set; }

        [Display(Name = "Versione")]
        public string Versione { get; set; }

        [Display(Name = "Pagina di ritorno")]
        public string Ritorno { get; set; }

        public EliminaLavoratoreCommand ToEliminaLavoratoreCommand(DateTimeOffset istante) => new()
        {
            Id = Id,
            SostitutoId = SostitutoId,
            Versione = Versione,
            Istante = istante
        };
    }
}
