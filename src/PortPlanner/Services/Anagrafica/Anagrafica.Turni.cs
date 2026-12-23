using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Anagrafica
{
    public record TurniLavoratoreQuery(Guid DipendenteId, DateTimeOffset Istante, PerimetroTeamCapogruppo Perimetro = null);
    public record TurnoLavoratoreDTO(DateOnly Data, Slot Slot, Guid BarcaId, string Barca, string Sito, Ruolo Ruolo, string Anomalia);
    public record TurniLavoratoreDTO(IReadOnlyList<TurnoLavoratoreDTO> Futuri, IReadOnlyList<TurnoLavoratoreDTO> Passati);

    public partial class AnagraficaService
    {
        public async Task<TurniLavoratoreDTO> Query(TurniLavoratoreQuery qry)
        {
            var d = qry.Perimetro == null
                ? await CaricaLavoratore(qry.DipendenteId, false)
                : await DipendentiDelTeam(qry.Perimetro).AsNoTracking()
                    .Include(p => p.Ruoli).Include(p => p.Patenti).SingleOrDefaultAsync(p => p.Id == qry.DipendenteId);
            if (d == null)
                return null;

            var righe = await _dbContext.AssegnazioniPersone.AsNoTracking()
                .Where(a => a.DipendenteId == d.Id)
                .Select(a => new
                {
                    a.AssegnazioneTeam.Data, a.AssegnazioneTeam.Slot, a.AssegnazioneTeam.BarcaId,
                    Barca = a.AssegnazioneTeam.Barca.Nome, Sito = a.AssegnazioneTeam.Barca.Sito.Nome, a.Ruolo
                }).OrderBy(a => a.Data).ThenBy(a => a.Slot).ToListAsync();
            var (futuri, passati) = (new List<TurnoLavoratoreDTO>(), new List<TurnoLavoratoreDTO>());
            foreach (var a in righe)
            {
                var futuro = RichiesteTempo.FineSlot(a.Data, a.Slot) > qry.Istante;
                var anomalia = d.AnomaliaDiAssegnazione(a.Ruolo);
                if (qry.Perimetro != null)
                {
                    var anomalie = d.AnomalieDiTurno(a.Ruolo, a.Data);
                    anomalia = anomalie.Count == 0 ? null : string.Join(" · ", anomalie);
                }
                else
                {
                    var patente = d.Patenti.FirstOrDefault(p => p.Tipo == a.Ruolo.PatenteRichiesta());
                    if (patente?.StatoAl(a.Data) == StatoPatente.Scaduta)
                        anomalia = string.Join(" · ", new[] { anomalia, $"Patente {patente.Tipo} scaduta" }.Where(t => t != null));
                }
                (futuro ? futuri : passati).Add(new(a.Data, a.Slot, a.BarcaId, a.Barca, a.Sito, a.Ruolo, anomalia));
            }
            passati.Reverse();
            return new(futuri, passati);
        }
    }
}
