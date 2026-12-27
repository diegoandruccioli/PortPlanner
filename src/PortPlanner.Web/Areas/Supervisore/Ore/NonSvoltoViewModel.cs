using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Supervisore
{
    // Quello che il browser manda per segnare un turno come non svolto o per annullare: l'ora la decide il server.
    public class NonSvoltoViewModel
    {
        [Display(Name = "Turno")]
        public Guid AssegnazionePersonaId { get; set; }

        [Display(Name = "Notifiche")]
        public List<Guid> NotificaIds { get; set; }

        public SegnaNonSvoltoCommand ToSegnaNonSvoltoCommand(DateTimeOffset istante) => new()
        {
            AssegnazionePersonaId = AssegnazionePersonaId,
            Istante = istante
        };
    }
}
