using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PortPlanner.Domain
{
    public class Richiesta
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }

        public Guid DipendenteId { get; set; }
        public Dipendente Dipendente { get; set; }

        public Guid BarcaId { get; set; }
        public Barca Barca { get; set; }

        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Ruolo Ruolo { get; set; }

        public Guid TeamRichiedenteId { get; set; }
        public Team TeamRichiedente { get; set; }

        // Vuoto quando la persona non ha team e la richiesta è rivolta al supervisore.
        public Guid? TeamDestinatarioId { get; set; }
        public Team TeamDestinatario { get; set; }

        public Guid RichiedenteId { get; set; }
        public Utente Richiedente { get; set; }

        public StatoRichiesta Stato { get; set; } = StatoRichiesta.InAttesa;

        public Guid? DecisaDaId { get; set; }
        public Utente DecisaDa { get; set; }
        public DateTime? DecisaIl { get; set; }
    }
}
