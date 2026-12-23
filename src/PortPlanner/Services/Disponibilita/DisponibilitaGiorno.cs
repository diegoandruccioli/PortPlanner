using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using PortPlanner.Services.Shared;
using PortPlanner.Domain;

namespace PortPlanner.Services.Disponibilita
{
    // Rappresenta la disponibilità dichiarata da un lavoratore a chiamata per un giorno.
    public class DisponibilitaGiorno
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }

        public Guid DipendenteId { get; set; }
        public Dipendente Dipendente { get; set; }

        public DateOnly Data { get; set; }
        public bool Disponibile { get; set; }
    }
}
