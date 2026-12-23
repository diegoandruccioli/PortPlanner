using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Notifiche
{
    // «Correzione delle tue ore»: il supervisore segna un turno come non svolto (o lo ripristina).
    public partial class NotificheService
    {
        private static string TestoNonSvolto(DateOnly data, Slot slot, string barca, string sito) =>
            $"{DescrizioneTurno(data, slot, barca, sito)} · segnato come non svolto";

        private static string TestoRipristinatoSvolto(DateOnly data, Slot slot, string barca, string sito) =>
            $"{DescrizioneTurno(data, slot, barca, sito)} · ripristinato come svolto";

        // Il link porta alla pagina personale delle ore, dove resta visibile la correzione.
        internal static Notifica PreparaCorrezioneOre(Guid dipendenteId, DateOnly data, Slot slot, string barca,
            string sito, bool nonSvolto, DateTimeOffset istante)
        {
            var notifica = Prepara(new CreaNotificaCommand
            {
                DipendenteId = dipendenteId,
                Tipo = TipoNotifica.CorrezioneOre,
                Titolo = "Correzione delle tue ore",
                Dettaglio = nonSvolto ? TestoNonSvolto(data, slot, barca, sito) : TestoRipristinatoSvolto(data, slot, barca, sito),
                Link = "/Dipendente/Ore",
                Data = istante
            });
            notifica.Id = Guid.NewGuid();
            return notifica;
        }

        // Come per «Turno tolto» (D38): la notifica non letta sparisce; se è già stata letta resta e ne arriva
        // una di correzione, una sola anche se si annulla due volte. Gli id arrivano da fuori: si toccano solo le
        // notifiche di correzione di questo dipendente che descrivono proprio questo slot.
        internal static async Task<List<Notifica>> PreparaAnnullamentoCorrezioneOre(PortPlannerDbContext dbContext,
            List<Guid> notificaIds, Guid dipendenteId, DateOnly data, Slot slot, string barca, string sito,
            DateTimeOffset istante)
        {
            if (notificaIds == null || notificaIds.Count == 0)
                return new List<Notifica>();

            var descrizione = DescrizioneTurno(data, slot, barca, sito);
            var notifiche = await dbContext.Notifiche
                .Where(n => notificaIds.Contains(n.Id)
                    && n.DipendenteId == dipendenteId
                    && n.Tipo == TipoNotifica.CorrezioneOre
                    && n.Dettaglio.StartsWith(descrizione))
                .ToListAsync();
            var modificate = new List<Notifica>();
            var testo = TestoRipristinatoSvolto(data, slot, barca, sito);
            foreach (var notifica in notifiche)
            {
                if (!notifica.Letto)
                {
                    modificate.Add(notifica);
                    dbContext.Notifiche.Remove(notifica);
                    continue;
                }

                var giaCorretta = await dbContext.Notifiche.AnyAsync(n => n.DipendenteId == dipendenteId
                    && n.Tipo == TipoNotifica.CorrezioneOre && n.Dettaglio == testo && n.Data >= notifica.Data);
                if (giaCorretta)
                    continue;

                var dataCorrezione = istante < notifica.Data ? notifica.Data : istante;
                var correzione = PreparaCorrezioneOre(dipendenteId, data, slot, barca, sito, false, dataCorrezione);
                modificate.Add(notifica);
                dbContext.Notifiche.Add(correzione);
                modificate.Add(correzione);
            }

            return modificate;
        }
    }
}
