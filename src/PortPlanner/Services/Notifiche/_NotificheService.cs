using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Notifiche
{
    // Comando per creare una notifica personale destinata a un dipendente.
    public class CreaNotificaCommand
    {
        public Guid DipendenteId { get; set; }
        public TipoNotifica Tipo { get; set; }
        public string Titolo { get; set; }
        public string Dettaglio { get; set; }
        public string Link { get; set; }
        public DateTimeOffset Data { get; set; }
    }

    // Dati della notifica esposti dai servizi.
    public class NotificaDTO
    {
        public Guid Id { get; set; }
        public Guid DipendenteId { get; set; }
        public TipoNotifica Tipo { get; set; }
        public string Titolo { get; set; }
        public string Dettaglio { get; set; }
        public string Link { get; set; }
        public bool Letto { get; set; }
        public DateTimeOffset? PreavvisoFinoAl { get; set; }
        public DateTimeOffset Data { get; set; }
    }

    // Gestisce le notifiche personali dei dipendenti.
    public partial class NotificheService
    {
        private readonly PortPlannerDbContext _dbContext;
        private static readonly CultureInfo CulturaItaliana = CultureInfo.GetCultureInfo("it-IT");
        private const int MassimoDescrizioneTurno = 400;

        public NotificheService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<NotificaDTO> Handle(CreaNotificaCommand cmd)
        {
            var notifica = Prepara(cmd);
            if (await _dbContext.Dipendenti.AnyAsync(d => d.Id == cmd.DipendenteId) == false)
                throw new OperazioneNonConsentitaException("Il destinatario non è un dipendente.");

            _dbContext.Notifiche.Add(notifica);
            await _dbContext.SaveChangesAsync();
            return InDTO(notifica);
        }

        // Prepara una notifica validata così altri servizi possono salvarla nella stessa transazione.
        internal static Notifica Prepara(CreaNotificaCommand cmd)
        {
            ValidazioneMessaggio.Verifica(cmd.Titolo, cmd.Dettaglio, cmd.Link, cmd.Tipo);
            return new Notifica
            {
                DipendenteId = cmd.DipendenteId,
                Tipo = cmd.Tipo,
                Titolo = cmd.Titolo,
                Dettaglio = cmd.Dettaglio,
                Link = cmd.Link,
                Letto = false,
                Data = cmd.Data
            };
        }

        // «Gio 19 mar · 12 – 18 · Barca A · Sito 1»: identifica lo slot a cui si riferisce una notifica di turno.
        internal static string DescrizioneTurno(DateOnly data, Slot slot, string barca, string sito)
        {
            var giorno = data.ToString("ddd d MMM", CulturaItaliana);
            giorno = char.ToUpper(giorno[0], CulturaItaliana) + giorno[1..];
            var descrizione = $"{giorno} · {slot.OraInizio()} – {slot.OraFine()} · {barca} · {sito}";

            // Lascia spazio al finale della frase: il dettaglio di una notifica non supera i 500 caratteri.
            return descrizione.Length <= MassimoDescrizioneTurno
                ? descrizione
                : descrizione[..(MassimoDescrizioneTurno - 1)] + "…";
        }

        private static string TestoTurnoRimosso(DateOnly data, Slot slot, string barca, string sito) =>
            $"{DescrizioneTurno(data, slot, barca, sito)} · è stato annullato";

        private static string TestoTurnoRipristinato(DateOnly data, Slot slot, string barca, string sito) =>
            $"{DescrizioneTurno(data, slot, barca, sito)} · ripristinato dopo annullamento";

        private static Notifica PreparaDiTurno(Guid dipendenteId, TipoNotifica tipo, string titolo, string dettaglio,
            DateTimeOffset istante)
        {
            var notifica = Prepara(new CreaNotificaCommand
            {
                DipendenteId = dipendenteId,
                Tipo = tipo,
                Titolo = titolo,
                Dettaglio = dettaglio,
                Link = "/Dipendente/Turni",
                Data = istante
            });
            notifica.Id = Guid.NewGuid();
            return notifica;
        }

        internal static Notifica PreparaTurnoRimosso(Guid dipendenteId, DateOnly data, Slot slot, string barca,
            string sito, DateTimeOffset istante) =>
            PreparaDiTurno(dipendenteId, TipoNotifica.TurnoRimosso, "Turno tolto",
                TestoTurnoRimosso(data, slot, barca, sito), istante);

        internal static string AltroTeam(Guid? teamPersonaId, Team teamSlot) =>
            teamPersonaId == teamSlot.Id ? null : teamSlot.Nome;

        internal static Notifica PreparaNuovoTurno(Guid dipendenteId, Guid barcaId, DateOnly data, Slot slot, string barca,
            string sito, DateTimeOffset istante, string altroTeam = null)
        {
            var tipo = altroTeam == null ? TipoNotifica.NuovoTurno : TipoNotifica.AggiuntaAdAltroTeamPerSlot;
            var titolo = altroTeam == null ? "Nuovo turno assegnato" : $"Aggiunta al {altroTeam} per uno slot";
            var dettaglio = $"{DescrizioneTurno(data, slot, barca, sito)} · è stato assegnato";
            if (RegoleContrattuali.ValutaPreavviso(data, slot, istante) != null)
                dettaglio += " · Preavviso breve";

            var notifica = PreparaDiTurno(dipendenteId, tipo, titolo, dettaglio, istante);
            notifica.BarcaTurnoId = barcaId;
            notifica.GiornoTurno = data;
            notifica.SlotTurno = slot;
            return notifica;
        }

        internal static Notifica PreparaTurnoRipristinato(Guid dipendenteId, DateOnly data, Slot slot, string barca,
            string sito, DateTimeOffset istante) =>
            PreparaDiTurno(dipendenteId, TipoNotifica.NuovoTurno, "Nuovo turno assegnato",
                TestoTurnoRipristinato(data, slot, barca, sito), istante);

        internal static Dictionary<Guid, List<Guid>> RegistraNotifiche(IEnumerable<Notifica> notifiche, out List<Guid> ids)
        {
            ids = new List<Guid>();
            var perDipendente = new Dictionary<Guid, List<Guid>>();
            foreach (var notifica in notifiche)
                RegistraNotifica(ids, perDipendente, notifica.DipendenteId, notifica.Id);
            return perDipendente;
        }

        internal static void RegistraNotifica(List<Guid> notificaIds,
            Dictionary<Guid, List<Guid>> notifichePerDipendente, Guid dipendenteId, Guid notificaId)
        {
            notificaIds.Add(notificaId);
            if (!notifichePerDipendente.TryGetValue(dipendenteId, out var ids))
            {
                ids = new List<Guid>();
                notifichePerDipendente.Add(dipendenteId, ids);
            }
            ids.Add(notificaId);
        }

        // Gli id arrivano da fuori: si toccano solo le notifiche di turno di questi destinatari che descrivono
        // proprio questo slot. Se una notifica già letta ha la sua correzione, un secondo annullamento non ne crea altre.
        internal static async Task<List<Notifica>> PreparaAnnullamentoTurni(PortPlannerDbContext dbContext,
            List<Guid> notificaIds, List<Guid> dipendenteIds, DateOnly data, Slot slot, string barca, string sito,
            DateTimeOffset istante)
        {
            if (notificaIds == null || notificaIds.Count == 0 || dipendenteIds.Count == 0)
                return new List<Notifica>();

            var descrizione = DescrizioneTurno(data, slot, barca, sito);
            var notifiche = await dbContext.Notifiche
                .Where(n => notificaIds.Contains(n.Id)
                    && dipendenteIds.Contains(n.DipendenteId)
                    && (n.Tipo == TipoNotifica.TurnoRimosso || n.Tipo == TipoNotifica.NuovoTurno
                        || n.Tipo == TipoNotifica.AggiuntaAdAltroTeamPerSlot)
                    && n.Dettaglio.StartsWith(descrizione))
                .ToListAsync();
            var modificate = new List<Notifica>();
            foreach (var notifica in notifiche)
            {
                if (!notifica.Letto)
                {
                    modificate.Add(notifica);
                    dbContext.Notifiche.Remove(notifica);
                    continue;
                }

                var daTogliere = notifica.Tipo is TipoNotifica.NuovoTurno or TipoNotifica.AggiuntaAdAltroTeamPerSlot;
                var testo = daTogliere
                    ? TestoTurnoRimosso(data, slot, barca, sito)
                    : TestoTurnoRipristinato(data, slot, barca, sito);
                var tipoCorrezione = daTogliere ? TipoNotifica.TurnoRimosso : TipoNotifica.NuovoTurno;
                var giaCorretta = await dbContext.Notifiche.AnyAsync(n => n.DipendenteId == notifica.DipendenteId
                    && n.Tipo == tipoCorrezione && n.Dettaglio == testo && n.Data >= notifica.Data);
                if (giaCorretta)
                    continue;

                var dataCorrezione = istante < notifica.Data ? notifica.Data : istante;
                var correzione = daTogliere
                    ? PreparaTurnoRimosso(notifica.DipendenteId, data, slot, barca, sito, dataCorrezione)
                    : PreparaTurnoRipristinato(notifica.DipendenteId, data, slot, barca, sito, dataCorrezione);
                modificate.Add(notifica);
                dbContext.Notifiche.Add(correzione);
                modificate.Add(correzione);
            }

            return modificate;
        }

        public async Task SegnaComeLetto(Guid notificaId, Guid dipendenteId)
        {
            var notifica = await _dbContext.Notifiche
                .SingleOrDefaultAsync(n => n.Id == notificaId && n.DipendenteId == dipendenteId)
                ?? throw new OperazioneNonConsentitaException("La notifica non esiste più.");
            notifica.Letto = true;
            await _dbContext.SaveChangesAsync();
        }

        public async Task<List<Guid>> SegnaTuttiComeLetti(Guid dipendenteId)
        {
            var notifiche = await _dbContext.Notifiche
                .Where(n => n.DipendenteId == dipendenteId && n.Letto == false)
                .ToListAsync();
            foreach (var notifica in notifiche)
                notifica.Letto = true;
            await _dbContext.SaveChangesAsync();
            return notifiche.Select(n => n.Id).ToList();
        }

        // Ripristina come non lette le notifiche dello snapshot solo se corrispondono allo stato attuale.
        public async Task RipristinaNonLetti(Guid dipendenteId, IReadOnlyCollection<Guid> notificaIds)
        {
            if (notificaIds == null || notificaIds.Count == 0)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            var distinctIds = notificaIds.Distinct().ToList();
            var notifiche = await _dbContext.Notifiche
                .Where(n => n.DipendenteId == dipendenteId && distinctIds.Contains(n.Id))
                .ToListAsync();
            var esistonoAltriNonLetti = await _dbContext.Notifiche
                .AnyAsync(n => n.DipendenteId == dipendenteId && n.Letto == false);
            if (notifiche.Count != distinctIds.Count || notifiche.Any(n => !n.Letto) || esistonoAltriNonLetti)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            foreach (var notifica in notifiche)
                notifica.Letto = false;
            await _dbContext.SaveChangesAsync();
        }

        internal static NotificaDTO InDTO(Notifica notifica) => new()
        {
            Id = notifica.Id,
            DipendenteId = notifica.DipendenteId,
            Tipo = notifica.Tipo,
            Titolo = notifica.Titolo,
            Dettaglio = notifica.Dettaglio,
            Link = notifica.Link,
            Letto = notifica.Letto,
            Data = notifica.Data
        };
    }
}
