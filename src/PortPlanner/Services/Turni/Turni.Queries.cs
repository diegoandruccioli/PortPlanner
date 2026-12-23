using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Turni
{
    public class TurniDipendenteQuery
    {
        public Guid DipendenteId { get; set; }
        public DateTimeOffset Istante { get; set; }
        public DateOnly Oggi { get; set; }
    }

    public class TurniDipendenteDTO
    {
        internal Guid DipendenteId { get; set; }
        public TipoContratto TipoContratto { get; set; }
        public List<TurniDipendenteGiornoDTO> Giorni { get; set; } = new();
    }

    public class TurniDipendenteGiornoDTO
    {
        public DateOnly Data { get; set; }
        public List<TurnoDipendenteDTO> Turni { get; set; } = new();
    }

    public class TurnoDipendenteDTO
    {
        public Slot Slot { get; set; }
        public string BarcaNome { get; set; }
        public string SitoNome { get; set; }
        public string TeamNome { get; set; }
        public string CapogruppoNome { get; set; }
        public Ruolo Ruolo { get; set; }
        public bool InCorso { get; set; }
        public DateTimeOffset? PreavvisoFinoAl { get; set; }

        // La notifica resta associata all'ingresso originale anche quando Annulla ricrea la riga.
        internal Guid BarcaId { get; set; }
        internal DateTimeOffset? AssegnatoIl { get; set; }
    }

    public partial class TurniService
    {
        public async Task<TurniDipendenteDTO> Query(TurniDipendenteQuery qry)
        {
            var tipoContratto = await _dbContext.Dipendenti
                .AsNoTracking()
                .Where(d => d.Id == qry.DipendenteId)
                .Select(d => (TipoContratto?)d.TipoContratto)
                .SingleOrDefaultAsync();

            if (tipoContratto == null)
                throw new InvalidOperationException($"Il dipendente {qry.DipendenteId} non esiste.");

            // Gli incarichi segnati come non svolti non compaiono nei turni personali.
            var assegnazioni = await _dbContext.AssegnazioniPersone
                .AsNoTracking()
                .Where(p => p.DipendenteId == qry.DipendenteId
                    && p.NonSvolto == false
                    && p.AssegnazioneTeam.Data >= qry.Oggi)
                .Select(p => new
                {
                    p.AssegnatoIl,
                    p.AssegnazioneTeam.BarcaId,
                    p.AssegnazioneTeam.Data,
                    p.AssegnazioneTeam.Slot,
                    BarcaNome = p.AssegnazioneTeam.Barca.Nome,
                    SitoNome = p.AssegnazioneTeam.Barca.Sito.Nome,
                    TeamNome = p.AssegnazioneTeam.Team.Nome,
                    Capogruppo = p.AssegnazioneTeam.Team.Capogruppo.Utente,
                    p.AssegnazioneTeam.Team.CapogruppoStorico,
                    p.Ruolo
                })
                .ToListAsync();

            var turni = new List<(DateOnly Data, TurnoDipendenteDTO Turno)>();
            foreach (var assegnazione in assegnazioni)
            {
                var inizioSlot = RichiesteTempo.InizioSlot(assegnazione.Data, assegnazione.Slot);
                var fineSlot = RichiesteTempo.FineSlot(assegnazione.Data, assegnazione.Slot);
                // Un turno termina quando la sua fine coincide con o precede l'istante corrente.
                if (fineSlot <= qry.Istante)
                    continue;

                // Dopo l'esclusione dei terminati, gli altri turni sono in corso se iniziati, altrimenti futuri.
                turni.Add((assegnazione.Data, new TurnoDipendenteDTO
                {
                    BarcaId = assegnazione.BarcaId,
                    AssegnatoIl = assegnazione.AssegnatoIl,
                    PreavvisoFinoAl = RegoleContrattuali.MostraPreavvisoBreve(
                        assegnazione.Data, assegnazione.Slot, assegnazione.AssegnatoIl, qry.Istante) ? fineSlot : null,
                    Slot = assegnazione.Slot,
                    BarcaNome = assegnazione.BarcaNome,
                    SitoNome = assegnazione.SitoNome,
                    TeamNome = assegnazione.TeamNome,
                    CapogruppoNome = assegnazione.Capogruppo?.NomeCompleto ?? assegnazione.CapogruppoStorico,
                    Ruolo = assegnazione.Ruolo,
                    // L'istante d'inizio è incluso nello stato in corso; prima di allora il turno è futuro.
                    InCorso = inizioSlot <= qry.Istante
                }));
            }

            return new TurniDipendenteDTO
            {
                DipendenteId = qry.DipendenteId,
                TipoContratto = tipoContratto.Value,
                // I turni sono raggruppati per data dopo essere stati ordinati per giorno e slot.
                Giorni = turni
                    .OrderBy(t => t.Data)
                    .ThenBy(t => t.Turno.Slot)
                    .GroupBy(t => t.Data)
                    .Select(g => new TurniDipendenteGiornoDTO
                    {
                        Data = g.Key,
                        Turni = g.Select(t => t.Turno).ToList()
                    })
                    .ToList()
            };
        }
    }
}
