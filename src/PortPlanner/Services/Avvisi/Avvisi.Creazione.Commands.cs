using System;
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

    public partial class AvvisiService
    {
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
