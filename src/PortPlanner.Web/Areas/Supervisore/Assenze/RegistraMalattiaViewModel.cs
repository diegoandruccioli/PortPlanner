using System;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Web.Areas.Supervisore.Assenze
{
    // Contiene i dati della malattia senza consentire al client di scegliere decisore o istante.
    public class RegistraMalattiaViewModel
    {
        [Display(Name = "Dipendente")]
        public Guid DipendenteId { get; set; }

        [Display(Name = "Dal")]
        public DateOnly Dal { get; set; }

        [Display(Name = "Al")]
        public DateOnly Al { get; set; }

        [Display(Name = "Motivo")]
        public string Motivo { get; set; }


        public RegistraMalattiaCommand ToRegistraMalattiaCommand(Guid decisoreId, DateTimeOffset istante) => new()
        {
            DipendenteId = DipendenteId,
            Dal = Dal,
            Al = Al,
            Motivo = Motivo,
            DecisoreId = decisoreId,
            Istante = istante
        };
    }
}
