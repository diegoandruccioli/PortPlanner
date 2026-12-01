using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PortPlanner.Domain
{
    public class Assenza
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }

        public Guid DipendenteId { get; set; }
        public Dipendente Dipendente { get; set; }

        public TipoAssenza Tipo { get; set; }

        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }

        public string Motivo { get; set; }

        public StatoAssenza Stato { get; set; }

        public string MotivoRifiuto { get; set; }

        public Guid? DecisoreId { get; set; }
        public Utente Decisore { get; set; }

        public DateTimeOffset? DecisaIl { get; set; }
    }
}
