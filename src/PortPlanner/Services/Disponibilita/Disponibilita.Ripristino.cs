using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PortPlanner.Services.Disponibilita
{
    // Dati necessari per ripristinare una settimana di disponibilità.
    public class RipristinaDisponibilitaCommand
    {
        public Guid DipendenteId { get; set; }
        public DateOnly InizioSettimana { get; set; }
        public List<DisponibilitaGiornoDTO> GiorniPrecedenti { get; set; } = new();
        public List<DisponibilitaGiornoDTO> GiorniDopoSalvataggio { get; set; } = new();
    }

    // Esito del ripristino della disponibilità.
    public class RipristinaDisponibilitaDTO
    {
        public List<DisponibilitaGiornoDTO> Giorni { get; set; } = new();
    }

    // Dati necessari per ripristinare le preferenze di slot.
    public class RipristinaPreferenzeSlotCommand
    {
        public Guid DipendenteId { get; set; }
        public List<PortPlanner.Domain.Slot> PreferenzePrecedenti { get; set; } = new();
        public List<PortPlanner.Domain.Slot> PreferenzeDopoSalvataggio { get; set; } = new();
    }

    // Esito del ripristino delle preferenze di slot.
    public class RipristinaPreferenzeSlotDTO
    {
        public List<PortPlanner.Domain.Slot> Slot { get; set; } = new();
    }

    public partial class DisponibilitaService
    {
        public Task<RipristinaDisponibilitaDTO> Handle(RipristinaDisponibilitaCommand cmd) =>
            throw new NotImplementedException();

        public Task<RipristinaPreferenzeSlotDTO> Handle(RipristinaPreferenzeSlotCommand cmd) =>
            throw new NotImplementedException();
    }
}
