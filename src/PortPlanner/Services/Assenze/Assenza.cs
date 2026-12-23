using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using PortPlanner.Services.Shared;
using PortPlanner.Domain;

namespace PortPlanner.Services.Assenze
{
    // Un'assenza registra il periodo, il tipo e l'esito della richiesta o della registrazione.
    public class Assenza
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }

        public Guid DipendenteId { get; set; }
        public Dipendente Dipendente { get; set; }

        public TipoAssenza Tipo { get; set; }

        // Il periodo è espresso in giorni interi e comprende sia Dal sia Al.
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }

        // Il motivo fornito da chi richiede o registra l'assenza è facoltativo.
        public string Motivo { get; set; }

        // La malattia viene registrata direttamente nello stato Approvata.
        public StatoAssenza Stato { get; set; }

        // Il motivo del rifiuto è facoltativo.
        public string MotivoRifiuto { get; set; }

        // Decisore e istante vengono conservati quando l'assenza è approvata o rifiutata.
        public Guid? DecisoreId { get; set; }
        public Utente Decisore { get; set; }

        public DateTimeOffset? DecisaIl { get; set; }
    }

    // Stati possibili per una richiesta di ferie o permesso e per una malattia registrata.
    public enum StatoAssenza
    {
        InAttesa,
        Approvata,
        Rifiutata
    }

    // Tipi di assenza gestiti dal dominio.
    public enum TipoAssenza
    {
        Ferie,
        Permesso,
        Malattia
    }
}
