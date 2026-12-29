using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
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

        internal static IQueryable<Richiesta> RichiesteDelLavoratore(PortPlannerDbContext db, Guid dipendenteId, Guid utenteId) =>
            db.Richieste.Where(r => r.DipendenteId == dipendenteId || r.RichiedenteId == utenteId ||
                r.DestinatarioId == utenteId || r.DecisoreId == utenteId);

        internal static bool DaAnnullarePerEliminazione(Richiesta r, Guid dipendenteId, Guid utenteId) =>
            r.Stato == StatoRichiesta.InAttesa &&
            (r.DipendenteId == dipendenteId || r.RichiedenteId == utenteId || r.DestinatarioId == utenteId);

        internal static void ScollegaLavoratore(Richiesta r, Guid dipendenteId, Guid utenteId)
        {
            if (DaAnnullarePerEliminazione(r, dipendenteId, utenteId))
                r.Stato = StatoRichiesta.Annullata;
            if (r.DipendenteId == dipendenteId)
            {
                r.DipendenteIdStorico ??= dipendenteId;
                r.DipendenteId = null;
                r.Dipendente = null;
            }
            if (r.RichiedenteId == utenteId)
            {
                r.RichiedenteId = null;
                r.Richiedente = null;
            }
            if (r.DestinatarioId == utenteId)
            {
                r.DestinatarioId = null;
                r.Destinatario = null;
            }
            if (r.DecisoreId == utenteId)
            {
                r.DecisoreId = null;
                r.Decisore = null;
            }
        }

        internal static async Task<List<Guid>> AnnullaPerSlot(PortPlannerDbContext db, AnnullaRichiesteSlotCommand cmd, bool salva)
        {
            var richieste = await db.Richieste
                .Where(r => r.BarcaId == cmd.BarcaId
                    && r.Data == cmd.Data
                    && r.Slot == cmd.Slot
                    && r.TeamRichiedenteId == cmd.TeamRichiedenteId
                    && (cmd.DipendenteId == null || r.DipendenteId == cmd.DipendenteId.Value)
                    && (r.Stato == StatoRichiesta.InAttesa
                        || r.Stato == StatoRichiesta.Accettata && r.AssegnazionePersonaId != null))
                .ToListAsync();

            var assegnazioneIds = richieste.Where(r => r.AssegnazionePersonaId.HasValue)
                .Select(r => r.AssegnazionePersonaId.Value).ToList();
            var lavoratori = await db.AssegnazioniPersone.AsNoTracking()
                .Where(a => assegnazioneIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.DipendenteId);
            var toccate = new List<Guid>();
            foreach (var richiesta in richieste)
            {
                if (richiesta.Stato == StatoRichiesta.InAttesa)
                {
                    richiesta.Stato = StatoRichiesta.Annullata;
                    toccate.Add(richiesta.Id);
                }
                else
                {
                    var dipendenteId = lavoratori.TryGetValue(richiesta.AssegnazionePersonaId.Value, out var lavoratore)
                        ? (Guid?)lavoratore : null;
                    richiesta.ScollegaAssegnazione(dipendenteId);
                    toccate.Add(richiesta.Id);
                }
            }

            if (salva && toccate.Count > 0)
                await db.SaveChangesAsync();

            return toccate;
        }

        // Se arriva un turno appena ricreato, collegamenti e stati saranno salvati con il turno.
        internal static async Task<List<Guid>> RipristinaPerSlot(PortPlannerDbContext db, RipristinaRichiesteSlotCommand cmd, AssegnazioneTeam turnoDaSalvare)
        {
            var ids = cmd.RichiestaIds.Distinct().ToList();
            if (ids.Count == 0)
                return new List<Guid>();

            var richieste = await db.Richieste
                .Where(r => ids.Contains(r.Id))
                .ToListAsync();
            if (richieste.Count != ids.Count)
                throw new OperazioneNonConsentitaException("Una o più richieste da ripristinare non esistono.");

            var teamIds = richieste.Select(r => r.TeamRichiedenteId).OfType<Guid>().Distinct().ToList();
            var teamEsistenti = new HashSet<Guid>(await db.Team.AsNoTracking()
                .Where(t => teamIds.Contains(t.Id) && t.DataArchiviazione == null).Select(t => t.Id).ToListAsync());
            var toccate = new List<Guid>();
            foreach (var richiesta in richieste)
            {
                if (richiesta.TeamRichiedenteId is not Guid teamId || !teamEsistenti.Contains(teamId))
                    continue;

                if (richiesta.Stato == StatoRichiesta.Annullata
                    && richiesta.DipendenteId.HasValue && richiesta.RichiedenteId.HasValue && richiesta.DestinatarioId.HasValue
                    && RichiesteTempo.InizioSlot(richiesta.Data, richiesta.Slot) > cmd.Istante)
                {
                    // Se nel frattempo ne è nata una uguale, questa resta annullata: non devono essercene due.
                    var doppione = await db.Richieste.AnyAsync(r =>
                        r.Id != richiesta.Id
                        && r.DipendenteId == richiesta.DipendenteId
                        && r.Data == richiesta.Data
                        && r.Slot == richiesta.Slot
                        && r.TeamRichiedenteId == richiesta.TeamRichiedenteId
                        && r.Stato == StatoRichiesta.InAttesa);
                    if (doppione)
                        continue;

                    richiesta.Stato = StatoRichiesta.InAttesa;
                    toccate.Add(richiesta.Id);
                    continue;
                }

                if (richiesta.Stato != StatoRichiesta.Accettata || richiesta.AssegnazionePersonaId != null)
                    continue;

                var assegnazionePersona = turnoDaSalvare != null
                    ? turnoDaSalvare.Persone.SingleOrDefault(p => p.DipendenteId == richiesta.DipendenteId)
                    : await db.AssegnazioniPersone.SingleOrDefaultAsync(p =>
                        p.DipendenteId == richiesta.DipendenteId
                        && p.AssegnazioneTeam.BarcaId == richiesta.BarcaId
                        && p.AssegnazioneTeam.Data == richiesta.Data
                        && p.AssegnazioneTeam.Slot == richiesta.Slot
                        && p.AssegnazioneTeam.TeamId == richiesta.TeamRichiedenteId);
                if (assegnazionePersona == null)
                    continue;

                var giaCollegata = richieste.Any(r => r.Id != richiesta.Id && r.AssegnazionePersonaId == assegnazionePersona.Id)
                    || await db.Richieste.AnyAsync(r =>
                        r.Id != richiesta.Id && r.AssegnazionePersonaId == assegnazionePersona.Id);
                if (giaCollegata)
                    throw new OperazioneNonConsentitaException("L'assegnazione della persona è già collegata a un'altra richiesta.");

                richiesta.AssegnazionePersona = assegnazionePersona;
                richiesta.AssegnazionePersonaId = assegnazionePersona.Id;
                richiesta.ConservaAssegnazioneStorica(assegnazionePersona.Id, assegnazionePersona.DipendenteId);
                toccate.Add(richiesta.Id);
            }

            if (turnoDaSalvare == null && toccate.Count > 0)
                await db.SaveChangesAsync();

            return toccate;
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
