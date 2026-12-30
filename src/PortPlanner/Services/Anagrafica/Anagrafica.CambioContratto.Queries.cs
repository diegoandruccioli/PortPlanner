using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Anagrafica
{
    public class AnteprimaCambioContrattoQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Oggi { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class AnteprimaCambioContrattoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public TipoContratto TipoAttuale { get; set; }
        public int? OreAttuali { get; set; }
        public TipoContratto NuovoTipo { get; set; }
        public string TeamCapogruppoBloccante { get; set; }
        public int TurniFuturi { get; set; }
        public IReadOnlyList<TurnoConAvvisoDTO> TurniConAvviso { get; set; }
        public int DisponibilitaDaCancellare { get; set; }
        public string Versione { get; set; }
    }

    public partial class AnagraficaService
    {
        public async Task<AnteprimaCambioContrattoDTO> Query(AnteprimaCambioContrattoQuery qry)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            var d = await _dbContext.Dipendenti.AsNoTracking()
                .Include(x => x.Utente).Include(x => x.Team)
                .SingleOrDefaultAsync(x => x.Id == qry.DipendenteId);
            if (d == null)
                return null;

            var team = d.Team?.DataArchiviazione == null ? d.Team : null;
            var nuovoTipo = d.TipoContratto == TipoContratto.AContratto
                ? TipoContratto.AChiamata
                : TipoContratto.AContratto;
            var bloccante = team != null && team.CapogruppoId == d.Id && nuovoTipo == TipoContratto.AChiamata
                ? team.Nome
                : null;
            var contrattoIpotetico = new DatiContratto
            {
                Tipo = nuovoTipo,
                OreSettimanali = nuovoTipo == TipoContratto.AContratto ? 36 : null
            };
            var turniAnteprima = await ValidazioneService.AvvisiTurniFuturi(_dbContext, new AvvisiTurniFuturiQuery
            {
                DipendenteId = d.Id,
                Contratto = contrattoIpotetico,
                Istante = qry.Istante
            });
            var turniFuturi = await _dbContext.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.DipendenteId == d.Id && p.NonSvolto == false)
                .Select(p => p.AssegnazioneTeam)
                .CountAsync(a => RichiesteTempo.FineSlot(a.Data, a.Slot) > qry.Istante);
            var disponibilitaDaCancellare = nuovoTipo == TipoContratto.AContratto
                ? await _dbContext.DisponibilitaGiorni.CountAsync(r =>
                    r.DipendenteId == d.Id && r.Data >= qry.Oggi)
                : 0;
            var anteprima = new AnteprimaCambioContrattoDTO
            {
                Id = d.Id,
                Nome = d.Utente.NomeCompleto,
                TipoAttuale = d.TipoContratto,
                OreAttuali = d.OreSettimanali,
                NuovoTipo = nuovoTipo,
                TeamCapogruppoBloccante = bloccante,
                TurniFuturi = turniFuturi,
                TurniConAvviso = turniAnteprima,
                DisponibilitaDaCancellare = disponibilitaDaCancellare
            };
            anteprima.Versione = CalcolaVersioneAnteprima(d, team, anteprima);
            return anteprima;
        }

        private string CalcolaVersioneAnteprima(Dipendente d, Team team, AnteprimaCambioContrattoDTO anteprima)
        {
            var payload = new
            {
                d.Id,
                d.Utente.NomeCompleto,
                d.TipoContratto,
                d.OreSettimanali,
                d.TipoContrattoPrecedente,
                d.OreSettimanaliPrecedenti,
                d.DataCambioContratto,
                d.TeamId,
                Team = team == null ? null : new
                {
                    team.Id,
                    team.Versione,
                    team.CapogruppoId,
                    team.Nome
                },
                TurniFuturi = anteprima.TurniFuturi,
                DisponibilitaDaCancellare = anteprima.DisponibilitaDaCancellare,
                TeamCapogruppoBloccante = anteprima.TeamCapogruppoBloccante,
                TurniConAvviso = anteprima.TurniConAvviso
                    .Select(t => new { t.Data, t.Slot })
            };
            return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));
        }
    }
}
