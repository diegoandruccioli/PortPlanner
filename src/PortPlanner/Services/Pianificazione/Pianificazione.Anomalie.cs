using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Pianificazione
{
    // Le anomalie di chi lavora in un turno, comuni alla pagina 2.0 e alla griglia della Pianificazione.
    public partial class PianificazioneService
    {
        // Nell'ordine delle schermate. Servono Utente, Patenti e Ruoli delle persone caricati.
        private static List<(Dipendente Dipendente, Ruolo Ruolo, List<string> Anomalie)> AnomaliePersone(
            AssegnazioneTeam assegnazione, Dictionary<Guid, AssenzaDelGiornoDTO> assenti) =>
            assegnazione.Persone
                .OrderBy(p => p.Ruolo).ThenBy(p => p.Dipendente.Utente.Cognome).ThenBy(p => p.Dipendente.Utente.Nome)
                .Select(p =>
                {
                    var anomalie = p.Dipendente.AnomalieDiTurno(p.Ruolo, assegnazione.Data);
                    // Chi è assente resta assegnato: il turno è scoperto finché il supervisore non lo sostituisce.
                    if (assenti.TryGetValue(p.DipendenteId, out var assenza))
                        anomalie.Add($"In {assenza.Tipo.ToString().ToLowerInvariant()} {assenza.Periodo} · turno scoperto");

                    return (p.Dipendente, p.Ruolo, Anomalie: anomalie);
                })
                .ToList();

        private static List<string> AnomalieConNome(
            IEnumerable<(Dipendente Dipendente, Ruolo Ruolo, List<string> Anomalie)> persone) =>
            persone.SelectMany(p => p.Anomalie.Select(a => $"{a} ({p.Dipendente.Utente.NomeBreve})")).ToList();

        // I vincoli contrattuali dei turni confermati di un periodo, per persona, giorno e slot.
        private async Task<Dictionary<(Guid, DateOnly, Slot), List<AvvisoContrattualeDTO>>> Vincoli(DateOnly da, DateOnly a) =>
            (await _validazione.Query(new AvvisiTurniQuery { Dal = da, Al = a }))
                .ToDictionary(x => (x.DipendenteId, x.Data, x.Slot), x => x.Avvisi);

        // Le anomalie delle persone del turno, ciascuna seguita dai suoi vincoli contrattuali.
        private static List<(Dipendente Dipendente, Ruolo Ruolo, List<string> Anomalie)> AnomaliePersone(
            AssegnazioneTeam assegnazione, Dictionary<Guid, AssenzaDelGiornoDTO> assenti,
            Dictionary<(Guid, DateOnly, Slot), List<AvvisoContrattualeDTO>> vincoli)
        {
            var persone = AnomaliePersone(assegnazione, assenti);
            foreach (var persona in persone)
            {
                if (vincoli.TryGetValue((persona.Dipendente.Id, assegnazione.Data, assegnazione.Slot), out var avvisi))
                    persona.Anomalie.AddRange(avvisi.Select(x => x.Testo));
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

            var assentiPerGiorno = new Dictionary<DateOnly, Dictionary<Guid, AssenzaDelGiornoDTO>>();
            foreach (var data in griglia.Giorni)
                assentiPerGiorno[data] = await Assenti(data);

            foreach (var giorno in griglia.Siti.SelectMany(s => s.Giorni).Where(g => g.BarcaId != null))
            {
                foreach (var slot in giorno.Slot)
                {
                    if (!assegnazioni.TryGetValue((giorno.BarcaId.Value, giorno.Data, slot.Slot), out var assegnazione))
                        continue;

                    slot.Anomalie = AnomalieConNome(AnomaliePersone(assegnazione, assentiPerGiorno[giorno.Data], vincoli));
                }
            }
        }
    }
}
