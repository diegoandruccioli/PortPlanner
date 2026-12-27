using System;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Web.Areas.Supervisore.Assenze
{
    // Contiene l'identificativo della richiesta e il motivo facoltativo del rifiuto.
    public class RifiutaViewModel
    {
        [Display(Name = "Assenza")]
        public Guid AssenzaId { get; set; }

        [Display(Name = "Motivo")]
        public string Motivo { get; set; }


        public RifiutaAssenzaCommand ToRifiutaAssenzaCommand(Guid decisoreId, DateTimeOffset istante) => new()
        {
            AssenzaId = AssenzaId,
            DecisoreId = decisoreId,
            MotivoRifiuto = Motivo,
            Istante = istante
        };
    }
}
