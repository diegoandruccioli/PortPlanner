using System;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Web.Areas.Supervisore.Assenze
{
    // Contiene l'identificativo della richiesta da approvare.
    public class ApprovaViewModel
    {
        [Display(Name = "Assenza")]
        public Guid AssenzaId { get; set; }


        public ApprovaAssenzaCommand ToApprovaAssenzaCommand(Guid decisoreId, DateTimeOffset istante) => new()
        {
            AssenzaId = AssenzaId,
            DecisoreId = decisoreId,
            Istante = istante
        };
    }
}
