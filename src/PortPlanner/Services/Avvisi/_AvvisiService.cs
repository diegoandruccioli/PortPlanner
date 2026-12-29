using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Avvisi
{
    // Comando per creare un avviso informativo destinato a un capogruppo.
    public class CreaAvvisoCommand
    {
        public Guid CapogruppoId { get; set; }
        public TipoAvvisoInformativo Tipo { get; set; }
        public string Titolo { get; set; }
        public string Dettaglio { get; set; }
        public string Mittente { get; set; }
        public string Link { get; set; }
        public DateTimeOffset Data { get; set; }
    }

    // Dati dell'avviso esposti dai servizi.
    public class AvvisoDTO
    {
        public Guid Id { get; set; }
        public Guid CapogruppoId { get; set; }
        public TipoAvvisoInformativo Tipo { get; set; }
        public string Titolo { get; set; }
        public string Dettaglio { get; set; }
        public string Mittente { get; set; }
        public string Link { get; set; }
        public bool Letto { get; set; }
        public DateTimeOffset Data { get; set; }
    }

    // Gestisce gli avvisi del capogruppo.
    public partial class AvvisiService
    {
        private readonly PortPlannerDbContext _dbContext;

        public AvvisiService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<AvvisoDTO> Handle(CreaAvvisoCommand cmd)
        {
            var avviso = Prepara(cmd);
            if (await _dbContext.Team.AnyAsync(t => t.DataArchiviazione == null && t.CapogruppoId == cmd.CapogruppoId) == false)
                throw new OperazioneNonConsentitaException("Il destinatario non è un capogruppo.");

            _dbContext.Avvisi.Add(avviso);
            await _dbContext.SaveChangesAsync();
            return InDTO(avviso);
        }

        // Chi modifica il team può salvare l'avviso insieme all'appartenenza, dopo aver validato il destinatario.
        internal static Avviso Prepara(CreaAvvisoCommand cmd)
        {
            ValidazioneMessaggio.Verifica(cmd.Titolo, cmd.Dettaglio, cmd.Link, cmd.Tipo);
            if (cmd.Mittente?.Length > 80)
                throw new OperazioneNonConsentitaException("Il mittente non può superare 80 caratteri.");
            return new Avviso
            {
                CapogruppoId = cmd.CapogruppoId,
                Tipo = cmd.Tipo,
                Titolo = cmd.Titolo,
                Dettaglio = cmd.Dettaglio,
                Mittente = cmd.Mittente,
                Link = cmd.Link,
                Letto = false,
                Data = cmd.Data
            };
        }

        public async Task SegnaComeLetto(Guid avvisoId, Guid capogruppoId)
        {
            var avviso = await _dbContext.Avvisi
                .SingleOrDefaultAsync(a => a.Id == avvisoId && a.CapogruppoId == capogruppoId)
                ?? throw new OperazioneNonConsentitaException("L'avviso non esiste più.");
            avviso.Letto = true;
            await _dbContext.SaveChangesAsync();
        }

        public async Task RipristinaNonLetti(Guid capogruppoId, IReadOnlyCollection<Guid> avvisoIds)
        {
            if (avvisoIds == null || avvisoIds.Count == 0)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            var distinctIds = avvisoIds.Distinct().ToList();
            var avvisi = await _dbContext.Avvisi
                .Where(a => a.CapogruppoId == capogruppoId && distinctIds.Contains(a.Id))
                .ToListAsync();
            var esistonoAltriNonLetti = await _dbContext.Avvisi
                .AnyAsync(a => a.CapogruppoId == capogruppoId && a.Letto == false);
            if (avvisi.Count != distinctIds.Count || avvisi.Any(a => !a.Letto) || esistonoAltriNonLetti)
                throw new OperazioneNonConsentitaException("L'annullamento non è più disponibile.");

            foreach (var avviso in avvisi)
                avviso.Letto = false;
            await _dbContext.SaveChangesAsync();
        }

        public async Task<List<Guid>> SegnaTuttiComeLetti(Guid capogruppoId)
        {
            var avvisi = await _dbContext.Avvisi
                .Where(a => a.CapogruppoId == capogruppoId && a.Letto == false)
                .ToListAsync();
            foreach (var avviso in avvisi)
                avviso.Letto = true;
            await _dbContext.SaveChangesAsync();
            return avvisi.Select(a => a.Id).ToList();
        }

        internal static AvvisoDTO InDTO(Avviso avviso) => new()
        {
            Id = avviso.Id,
            CapogruppoId = avviso.CapogruppoId,
            Tipo = avviso.Tipo,
            Titolo = avviso.Titolo,
            Dettaglio = avviso.Dettaglio,
            Mittente = avviso.Mittente,
            Link = avviso.Link,
            Letto = avviso.Letto,
            Data = avviso.Data
        };
    }
}
