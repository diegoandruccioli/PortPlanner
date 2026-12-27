using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PortPlanner.Services.Shared
{
    // Una squadra. Ha sempre almeno un membro: il capogruppo.
    public class Team
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }

        public string Nome { get; set; }
        public Guid Versione { get; set; }

        // Valorizzata quando il team viene eliminato operativamente ma resta nello storico.
        public DateTimeOffset? DataArchiviazione { get; set; }

        // Il capogruppo è un incarico fisso, senza sostituto. Può essere un membro qualsiasi del team.
        public Guid? CapogruppoId { get; set; }
        [ForeignKey(nameof(CapogruppoId))]
        public Dipendente Capogruppo { get; set; }
        public string CapogruppoStorico { get; set; }

        public ICollection<Dipendente> Membri { get; set; } = new List<Dipendente>();
    }
}
