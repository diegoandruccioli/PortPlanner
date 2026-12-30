using System;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Shared;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class GestioneBarcaViewModel
    {
        public Guid BarcaId { get; set; }
        public string Versione { get; set; }
        public AzioneGestioneBarca Azione { get; set; }
        public DateOnly? Data { get; set; }
        public Slot? Slot { get; set; }
        public Guid? NuovoTeamId { get; set; }
        public bool Confermato { get; set; }

        public AnteprimaGestioneBarcaQuery ToAnteprimaGestioneBarcaQuery(DateTimeOffset istante) => new()
        {
            BarcaId = BarcaId,
            Versione = Versione,
            Azione = Azione,
            Data = Data,
            Slot = Slot,
            NuovoTeamId = NuovoTeamId,
            Oggi = Orologio.OggiAl(istante),
            Istante = istante
        };

        public GestisciBarcaCommand ToGestisciBarcaCommand(DateTimeOffset istante) => new()
        {
            BarcaId = BarcaId,
            Versione = Versione,
            Azione = Azione,
            Data = Data,
            Slot = Slot,
            NuovoTeamId = NuovoTeamId,
            Oggi = Orologio.OggiAl(istante),
            Istante = istante,
            Confermato = Confermato
        };
    }
}
