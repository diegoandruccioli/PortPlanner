using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Anagrafica
{
    public class DettaglioDipendenteQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Oggi { get; set; }
        public PerimetroTeamCapogruppo Perimetro { get; set; }
    }

    public class DettaglioPatenteDTO
    {
        public TipoPatente Tipo { get; set; }
        public DateOnly? Scadenza { get; set; }
        public StatoPatente? Stato { get; set; }
        public PatenteRuoloDTO Presentazione { get; set; }
    }

    public class DettaglioDipendenteDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public string Cognome { get; set; }
        public string NomeCompleto { get; set; }
        public string Email { get; set; }
        public string Telefono { get; set; }
        public TipoContratto TipoContratto { get; set; }
        public DateOnly DataAssunzione { get; set; }
        public int? OreSettimanali { get; set; }
        public IReadOnlyList<Ruolo> Ruoli { get; set; }
        public IReadOnlyList<DettaglioPatenteDTO> Patenti { get; set; }
        public string Team { get; set; }
        public string Capogruppo { get; set; }
        public bool IsCapogruppo { get; set; }
        public IReadOnlyList<string> Anomalie { get; set; }
        public TipoContratto? TipoContrattoPrecedente { get; set; }
        public int? OreSettimanaliPrecedenti { get; set; }
        public DateOnly? DataCambioContratto { get; set; }
    }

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
                return new DettaglioPatenteDTO
                {
                    Tipo = tipo,
                    Scadenza = patente?.Scadenza,
                    Stato = presentazione.Stato,
                    Presentazione = presentazione
                };
            }).ToArray();
            var team = d.Team?.DataArchiviazione == null ? d.Team : null;
            var responsabile = team?.Capogruppo?.Utente;
            return new DettaglioDipendenteDTO
            {
                Id = d.Id,
                Nome = d.Utente.Nome,
                Cognome = d.Utente.Cognome,
                NomeCompleto = d.Utente.NomeCompleto,
                Email = d.Utente.Email,
                Telefono = d.Telefono,
                TipoContratto = d.TipoContratto,
                DataAssunzione = d.DataInizioContratto,
                OreSettimanali = d.OreSettimanali,
                Ruoli = RuoliDel(d),
                Patenti = patenti,
                Team = team?.Nome,
                Capogruppo = responsabile?.NomeCompleto,
                IsCapogruppo = team?.CapogruppoId == d.Id,
                Anomalie = d.AnomalieAnagraficheAl(qry.Oggi),
                TipoContrattoPrecedente = d.TipoContrattoPrecedente,
                OreSettimanaliPrecedenti = d.OreSettimanaliPrecedenti,
                DataCambioContratto = d.DataCambioContratto
            };
        }
    }
}
