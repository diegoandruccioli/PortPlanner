using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Pianificazione
{
    // Le anomalie di chi lavora in un turno, comuni alla pagina 2.0 e alla griglia della Pianificazione.
    public partial class PianificazioneService
    {
        // Patenti e assegnazione, nell'ordine delle schermate. Contratto scaduto o non iniziato e assenze arrivano
        // con i vincoli da ValidazioneService. Servono Utente, Patenti e Ruoli delle persone caricati.
        private static List<(Dipendente Dipendente, Ruolo Ruolo, List<string> Anomalie)> AnomaliePersone(
            AssegnazioneTeam assegnazione) =>
            assegnazione.Persone
                .OrderBy(p => p.Ruolo).ThenBy(p => p.Dipendente.Utente.Cognome).ThenBy(p => p.Dipendente.Utente.Nome)
                .Select(p => (p.Dipendente, p.Ruolo,
                    Anomalie: p.Dipendente.AnomalieDiTurnoSenzaContratto(p.Ruolo, assegnazione.Data)))
                .ToList();

        private static List<string> AnomalieConNome(
            IEnumerable<(Dipendente Dipendente, Ruolo Ruolo, List<string> Anomalie)> persone) =>
            persone.SelectMany(p => p.Anomalie.Select(a => $"{a} ({p.Dipendente.Utente.NomeBreve})")).ToList();

        // I vincoli contrattuali dei turni confermati di un periodo, per persona, giorno e slot.
        private async Task<Dictionary<(Guid, DateOnly, Slot), List<AvvisoContrattualeDTO>>> Vincoli(
            DateOnly da, DateOnly a, Guid? assegnazioneId = null) =>
            (await _validazione.Query(new AvvisiTurniQuery { Dal = da, Al = a, AssegnazioneTeamId = assegnazioneId }))
                .ToDictionary(x => (x.DipendenteId, x.Data, x.Slot), x => x.Avvisi);

        // Le anomalie delle persone del turno, ciascuna seguita dai suoi avvisi di ValidazioneService.
        private static List<(Dipendente Dipendente, Ruolo Ruolo, List<string> Anomalie)> AnomaliePersone(
            AssegnazioneTeam assegnazione,
            Dictionary<(Guid, DateOnly, Slot), List<AvvisoContrattualeDTO>> vincoli, Guid? teamCheConsulta = null)
        {
            var persone = AnomaliePersone(assegnazione);
            foreach (var persona in persone)
            {
                var puoVedereIDettagli = !teamCheConsulta.HasValue || persona.Dipendente.TeamId == teamCheConsulta;
                if (!puoVedereIDettagli)
                    persona.Anomalie.Clear();

                if (vincoli.TryGetValue((persona.Dipendente.Id, assegnazione.Data, assegnazione.Slot), out var avvisi))
                {
                    if (puoVedereIDettagli)
                        persona.Anomalie.AddRange(avvisi.Select(x => x.Testo));
                    else if (avvisi.Any(x => x.Tipo == TipoAvviso.Assenza))
                        persona.Anomalie.Add("Assente · turno scoperto");
                }
            }

            return persone;
        }

        // Riempie le anomalie di ogni slot con un team: quelle della 2.0 più i vincoli contrattuali.
        private async Task AggiungiAnomalie(GrigliaDTO griglia, DateOnly da, DateOnly a)
        {
            var assegnazioni = (await _dbContext.AssegnazioniTeam
                    .AsNoTracking()
                    .Where(x => x.Data >= da && x.Data <= a)
                    .Include(x => x.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Utente)
                    .Include(x => x.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Patenti)
                    .Include(x => x.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Ruoli)
                    .ToListAsync())
                .ToDictionary(x => (x.BarcaId, x.Data, x.Slot));

            var vincoli = await Vincoli(da, a);

            foreach (var giorno in griglia.Siti.SelectMany(s => s.Giorni).Where(g => g.BarcaId != null))
            {
                foreach (var slot in giorno.Slot)
                {
                    if (!assegnazioni.TryGetValue((giorno.BarcaId.Value, giorno.Data, slot.Slot), out var assegnazione))
                        continue;

                    slot.Anomalie = AnomalieConNome(AnomaliePersone(assegnazione, vincoli));
                }
            }
        }
    }
}
