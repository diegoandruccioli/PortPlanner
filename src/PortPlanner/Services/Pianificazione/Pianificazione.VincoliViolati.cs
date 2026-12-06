using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Pianificazione
{
    // L'avviso al capogruppo quando il supervisore assegna una persona del suo team con un vincolo violato.
    public partial class PianificazioneService
    {
        private const int LunghezzaMassimaDettaglio = 500;

        private static readonly string[] GiorniAbbreviati = { "Dom", "Lun", "Mar", "Mer", "Gio", "Ven", "Sab" };

        private static readonly string[] MesiAbbreviati =
            { "gen", "feb", "mar", "apr", "mag", "giu", "lug", "ago", "set", "ott", "nov", "dic" };

        private async Task AvvisaVincolo(EsitoPersonaDTO esito, ComandoPersona cmd, Dipendente entra)
        {
            // L'avviso racconta cosa ha fatto il supervisore: quello che compone il capogruppo non lo produce.
            if (cmd.SoloDelTeam != null)
                return;

            var preparato = await PreparaAvvisoDiVincolo(cmd, entra);
            if (preparato is not { } avviso)
                return;

            esito.AvvisiIds.Add(avviso.Id);
            if (!esito.CapigruppoAvvisati.Contains(avviso.Capogruppo))
                esito.CapigruppoAvvisati.Add(avviso.Capogruppo);
        }

        // Aggiunge al contesto un avviso con tutti i motivi, da salvare insieme all'assegnazione.
        // Null se non c'è niente da segnalare o nessun capogruppo da avvisare. La persona arriva con l'utente.
        private async Task<(Guid Id, string Capogruppo)?> PreparaAvvisoDiVincolo(ComandoSlot cmd, Dipendente entra)
        {
            if (entra.TeamId == null)
                return null;

            var team = await _dbContext.Team
                .Include(t => t.Capogruppo).ThenInclude(c => c.Utente)
                .SingleOrDefaultAsync(t => t.Id == entra.TeamId && t.DataArchiviazione == null);
            if (team?.CapogruppoId == null)
                return null;

            // Gli stessi avvisi che il supervisore legge nel toast: le richieste in attesa non contano.
            var valutazione = await _validazione.Query(new ValutaTurnoQuery
            {
                DipendenteId = entra.Id,
                Data = cmd.Data,
                Slot = cmd.Slot,
                Istante = cmd.Istante
            });
            var motivi = valutazione.Avvisi.Select(a => a.Testo).ToList();
            if (motivi.Count == 0)
                return null;

            var barca = await _dbContext.Barche.SingleAsync(b => b.Id == cmd.BarcaId);
            var giorno = $"{GiorniAbbreviati[(int)cmd.Data.DayOfWeek]} {cmd.Data.Day} {MesiAbbreviati[cmd.Data.Month - 1]}";
            var dettaglio = $"{giorno} · Slot {cmd.Slot.OraInizio()} – {cmd.Slot.OraFine()} · {barca.Nome}. {string.Join(". ", motivi)}.";
            if (dettaglio.Length > LunghezzaMassimaDettaglio)
                dettaglio = dettaglio[..(LunghezzaMassimaDettaglio - 1)] + "…";

            var quanti = motivi.Count == 1 ? "un avviso" : $"{motivi.Count} avvisi";
            var avviso = AvvisiService.Prepara(new CreaAvvisoCommand
            {
                CapogruppoId = team.CapogruppoId.Value,
                Tipo = TipoAvvisoInformativo.VincoloContrattualeViolato,
                Titolo = $"{entra.Utente.NomeCompleto} assegnato con {quanti}",
                Dettaglio = dettaglio,
                Mittente = cmd.Mittente,
                Link = $"/Capogruppo/GestioneBarca?barcaId={cmd.BarcaId}",
                Data = cmd.Istante
            });
            _dbContext.Avvisi.Add(avviso);

            return (avviso.Id, $"{team.Capogruppo.Utente.NomeBreve} ({team.Nome})");
        }

        // Per l'"Annulla" della 2.0. Gli id arrivano da fuori: si tolgono solo gli avvisi di vincolo
        // destinati ai capigruppo di chi è nel turno che si sta annullando.
        private async Task TogliAvvisiDiVincolo(List<Guid> avvisiIds, List<Guid> dipendenteIds)
        {
            var capigruppo = await _dbContext.Dipendenti
                .Where(d => dipendenteIds.Contains(d.Id) && d.Team != null)
                .Select(d => d.Team.CapogruppoId)
                .ToListAsync();

            _dbContext.Avvisi.RemoveRange(await _dbContext.Avvisi
                .Where(a => avvisiIds.Contains(a.Id)
                    && a.Tipo == TipoAvvisoInformativo.VincoloContrattualeViolato
                    && capigruppo.Contains(a.CapogruppoId))
                .ToListAsync());
        }
    }
}
