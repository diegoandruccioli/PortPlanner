using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Services.Richieste
{
    // La richiesta mantiene separati richiedente, destinatario e decisore per conservare la storia della decisione.
    public class Richiesta
    {
        internal static async Task ScollegaDaAssegnazioni(PortPlannerDbContext db, IEnumerable<AssegnazionePersona> assegnazioni)
        {
            var perId = assegnazioni.ToDictionary(a => a.Id);
            if (perId.Count == 0)
                return;

            var richieste = await db.Richieste
                .Where(r => r.AssegnazionePersonaId.HasValue && perId.Keys.Contains(r.AssegnazionePersonaId.Value))
                .ToListAsync();
            foreach (var richiesta in richieste)
            {
                // Il comando può aver già scollegato la richiesta nel tracker, prima del salvataggio comune.
                if (richiesta.AssegnazionePersonaId is Guid id && perId.TryGetValue(id, out var assegnazione))
                    richiesta.ScollegaAssegnazione(assegnazione.DipendenteId);
            }
        }

        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }

        public Guid? DipendenteId { get; set; }
        public Dipendente Dipendente { get; set; }
        public Guid? DipendenteIdStorico { get; set; }

        public Guid BarcaId { get; set; }
        public Barca Barca { get; set; }

        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Ruolo Ruolo { get; set; }

        // Riferimento operativo: diventa vuoto se il team viene eliminato.
        public Guid? TeamRichiedenteId { get; set; }
        public Team TeamRichiedente { get; set; }

        // Identità immutabile del team al momento dell'invio, anche dopo la sua eliminazione.
        public Guid TeamRichiedenteIdStorico { get; set; }
        [Required]
        public string TeamRichiedenteNomeStorico { get; set; }

        public Guid? RichiedenteId { get; set; }
        public Utente Richiedente { get; set; }

        public Guid? DestinatarioId { get; set; }
        public Utente Destinatario { get; set; }

        public StatoRichiesta Stato { get; set; }

        public Guid? DecisoreId { get; set; }
        public Utente Decisore { get; set; }

        public DateTimeOffset? DecisaIl { get; set; }
        public Guid? DecisioneId { get; set; }

        public Guid? AssegnazionePersonaId { get; set; }
        public AssegnazionePersona AssegnazionePersona { get; set; }

        public Guid? AssegnazionePersonaIdStorico { get; set; }
        public Guid? AssegnazioneDipendenteIdStorico { get; set; }

        internal void ConservaAssegnazioneStorica(Guid assegnazioneId, Guid? dipendenteId)
        {
            if (AssegnazionePersonaIdStorico.HasValue)
                return;

            AssegnazionePersonaIdStorico = assegnazioneId;
            AssegnazioneDipendenteIdStorico = dipendenteId;
        }

        internal void ScollegaAssegnazione(Guid? dipendenteId)
        {
            if (AssegnazionePersonaId is Guid id)
                ConservaAssegnazioneStorica(id, dipendenteId);

            AssegnazionePersona = null;
            AssegnazionePersonaId = null;
        }
    }

    // Gli stati distinguono le decisioni esplicite dalle richieste ritirate o scadute automaticamente.
    public enum StatoRichiesta
    {
        InAttesa = 0,
        Accettata = 1,
        Rifiutata = 2,
        Scaduta = 3,
        Ritirata = 4,
        Annullata = 5
    }
}
