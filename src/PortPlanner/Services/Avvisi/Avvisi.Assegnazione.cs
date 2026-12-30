using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Avvisi
{
    public partial class AvvisiService
    {
        internal static async Task<List<string>> ValutaVincoli(PortPlannerDbContext db,
            Guid dipendente, DateOnly data, Slot slot, DateTimeOffset istante)
        {
            var esito = await ValidazioneService.ValutaTurno(db, new ValutaTurnoQuery
            {
                DipendenteId = dipendente, Data = data, Slot = slot, Istante = istante
            });
            return esito.Avvisi.Select(a => a.Testo).ToList();
        }

        internal static Avviso PreparaVincolo(Guid capogruppo, string persona, Barca barca,
            DateOnly data, Slot slot, string mittente, DateTimeOffset istante, IReadOnlyList<string> motivi)
        {
            var giorno = $"{data.AbbreviazioneGiorno()} {data.Day} {data.AbbreviazioneMese()}";
            var dettaglio = $"{giorno} · Slot {slot.OraInizio()} – {slot.OraFine()} · {barca.Nome}. {string.Join(". ", motivi)}.";
            var quanti = motivi.Count == 1 ? "un avviso" : $"{motivi.Count} avvisi";
            return Prepara(new CreaAvvisoCommand
            {
                CapogruppoId = capogruppo,
                Tipo = TipoAvvisoInformativo.VincoloContrattualeViolato,
                Titolo = Limita($"{persona} assegnato con {quanti}", 120),
                Dettaglio = Limita(dettaglio, 500),
                Mittente = Limita(mittente, 80),
                Link = $"/Capogruppo/GestioneBarca?barcaId={barca.Id}",
                Data = istante
            });
        }

        internal static IEnumerable<(Team Destinatario, Avviso Avviso)> PreparaCambioPerSlot(
            Team origine, Team ricevente, string persona, Barca barca, DateOnly data, Slot slot,
            string mittente, DateTimeOffset istante)
        {
            if (ricevente == null || origine?.Id == ricevente.Id)
                yield break;

            var dettaglio = $"{data:dd/MM/yyyy} · {slot.OraInizio()}–{slot.OraFine()} · {barca.Nome} · {barca.Sito.Nome}.";
            var provenienza = origine == null ? persona : $"{persona} ({origine.Nome})";
            var destinatari = new[]
            {
                (Team: ricevente, Titolo: $"{provenienza} lavora con il tuo team"),
                (Team: origine, Titolo: $"{persona} lavora con il {ricevente.Nome}")
            };
            foreach (var voce in destinatari.Where(v => v.Team?.CapogruppoId != null).DistinctBy(v => v.Team.CapogruppoId))
            {
                yield return (voce.Team, Prepara(new CreaAvvisoCommand
                {
                    CapogruppoId = voce.Team.CapogruppoId.Value,
                    Tipo = TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot,
                    Titolo = Limita(voce.Titolo, 120),
                    Dettaglio = Limita(dettaglio, 500),
                    Mittente = Limita(mittente, 80),
                    Data = istante
                }));
            }
        }

        internal static string Limita(string testo, int limite) =>
            testo?.Length > limite ? testo[..(limite - 1)] + "…" : testo;
    }
}
