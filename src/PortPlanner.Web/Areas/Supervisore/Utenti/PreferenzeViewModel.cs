using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class PreferenzeViewModel
    {
        [Display(Name = "Lavoratore")]
        public Guid Id { get; set; }

        [Display(Name = "Preferenze di slot")]
        public Slot[] Slot { get; set; } = Array.Empty<Slot>();

        public SalvaPreferenzeSlotCommand ToSalvaPreferenzeSlotCommand() => new()
        {
            DipendenteId = Id,
            Slot = Slot.ToList()
        };
    }
}
