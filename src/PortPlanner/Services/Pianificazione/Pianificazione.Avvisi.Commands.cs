using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Pianificazione
{
    // Collega i comandi della pagina 2.0 agli avvisi del capogruppo gestore.
    public partial class PianificazioneService
    {
        public async Task<EsitoSlotDTO> AssegnaTeamConAvviso(AssegnaTeamCommand cmd)
        {
            var esito = await Handle(cmd);
            if (cmd.TeamAttualeId != cmd.TeamId)
            {
                var team = await _dbContext.Team.SingleAsync(t => t.Id == cmd.TeamId);
                await AvvisaGestore(cmd.BarcaId, cmd.Istante, TipoAvvisoInformativo.TeamInseritoInBarcaGestita,
                    "Team inserito in barca gestita",
                    $"Il team {team.Nome} è stato inserito nello slot {cmd.Slot.OraInizio():00}:00–{cmd.Slot.OraFine():00}:00 del {cmd.Data:dd/MM/yyyy}.",
                    cmd.Mittente, cmd.TeamId);
            }

            return esito;
        }

        public async Task<EsitoSlotDTO> BloccaSlotConAvviso(BloccaSlotCommand cmd)
        {
            var esito = await Handle(cmd);
            await AvvisaGestore(cmd.BarcaId, cmd.Istante, TipoAvvisoInformativo.SlotSegnatoNonLavorativo,
                "Slot segnato non lavorativo",
                $"Lo slot {cmd.Slot.OraInizio():00}:00–{cmd.Slot.OraFine():00}:00 del {cmd.Data:dd/MM/yyyy} è stato segnato non lavorativo.",
                cmd.Mittente);
            return esito;
        }

        private async Task AvvisaGestore(Guid barcaId, DateTimeOffset istante, TipoAvvisoInformativo tipo, string titolo,
            string dettaglio, string mittente, Guid? teamAssegnatoId = null)
        {
            var barca = await _dbContext.Barche
                .Include(b => b.Gestione)
                .ThenInclude(g => g.TeamGestore)
                .SingleAsync(b => b.Id == barcaId);
            if (barca.Gestione?.TeamGestore == null)
                return;
            if (teamAssegnatoId == barca.Gestione.TeamGestoreId)
                return;

            _dbContext.Avvisi.Add(AvvisiService.Prepara(new CreaAvvisoCommand
            {
                CapogruppoId = barca.Gestione.TeamGestore.CapogruppoId.Value,
                Tipo = tipo,
                Titolo = titolo,
                Dettaglio = $"{dettaglio} Barca: {barca.Nome}.",
                Mittente = mittente,
                Data = istante
            }));
            await _dbContext.SaveChangesAsync();
        }
    }
}
