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
