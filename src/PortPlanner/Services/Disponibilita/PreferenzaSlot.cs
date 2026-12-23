using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using PortPlanner.Services.Shared;
using PortPlanner.Domain;

namespace PortPlanner.Services.Disponibilita
{
    // Rappresenta uno slot preferito da un lavoratore, indipendentemente dal contratto.
    public class PreferenzaSlot
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }

        public Guid DipendenteId { get; set; }
        public Dipendente Dipendente { get; set; }

        public Slot Slot { get; set; }
    }
}
