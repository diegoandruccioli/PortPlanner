using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Pianificazione
{
    // L'avviso al capogruppo quando il supervisore assegna una persona del suo team con un vincolo violato.
    public partial class PianificazioneService
    {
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
            var motivi = await AvvisiService.ValutaVincoli(_validazione, entra.Id, cmd.Data, cmd.Slot, cmd.Istante);
            if (motivi.Count == 0)
                return null;

            var barca = await _dbContext.Barche.SingleAsync(b => b.Id == cmd.BarcaId);
            var avviso = AvvisiService.PreparaVincolo(team.CapogruppoId.Value, entra.Utente.NomeCompleto, barca,
                cmd.Data, cmd.Slot, cmd.Mittente, cmd.Istante, motivi);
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
