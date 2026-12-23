using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Anagrafica
{
    public record DettaglioDipendenteQuery(Guid DipendenteId, DateOnly Oggi, PerimetroTeamCapogruppo Perimetro = null);

    public record DettaglioPatenteDTO(TipoPatente Tipo, DateOnly? Scadenza, StatoPatente? Stato, PatenteRuoloDTO Presentazione);

    public record DettaglioDipendenteDTO(
        Guid Id, string Nome, string Cognome, string NomeCompleto, string Email, string Telefono,
        TipoContratto TipoContratto, DateOnly DataAssunzione, int? OreSettimanali,
        IReadOnlyList<Ruolo> Ruoli, IReadOnlyList<DettaglioPatenteDTO> Patenti,
        string Team, string Capogruppo, bool IsCapogruppo, IReadOnlyList<string> Anomalie,
        TipoContratto? TipoContrattoPrecedente = null, int? OreSettimanaliPrecedenti = null,
        DateOnly? DataCambioContratto = null);

    public partial class AnagraficaService
    {
        public async Task<DettaglioDipendenteDTO> Query(DettaglioDipendenteQuery qry)
        {
            var fonte = qry.Perimetro == null ? _dbContext.Dipendenti : DipendentiDelTeam(qry.Perimetro);
            var d = await fonte.AsNoTracking()
                .Include(x => x.Utente)
                .Include(x => x.Ruoli)
                .Include(x => x.Patenti)
                .Include(x => x.Team).ThenInclude(t => t.Capogruppo).ThenInclude(c => c.Utente)
                .FirstOrDefaultAsync(x => x.Id == qry.DipendenteId);
            if (d == null)
                return null;

            var patenti = Enum.GetValues<TipoPatente>().Select(tipo =>
            {
                var patente = d.Patenti.SingleOrDefault(p => p.Tipo == tipo);
                var presentazione = PianificazioneService.PatentePer(d, tipo, qry.Oggi);
                return new DettaglioPatenteDTO(tipo, patente?.Scadenza, presentazione.Stato, presentazione);
            }).ToArray();
            var team = d.Team?.DataArchiviazione == null ? d.Team : null;
            var responsabile = team?.Capogruppo?.Utente;
            return new DettaglioDipendenteDTO(d.Id, d.Utente.Nome, d.Utente.Cognome, d.Utente.NomeCompleto,
                d.Utente.Email, d.Telefono, d.TipoContratto, d.DataInizioContratto,
                d.OreSettimanali, RuoliDel(d), patenti, team?.Nome,
                responsabile?.NomeCompleto,
                team?.CapogruppoId == d.Id, d.AnomalieAnagraficheAl(qry.Oggi),
                d.TipoContrattoPrecedente, d.OreSettimanaliPrecedenti, d.DataCambioContratto);
        }
    }
}
