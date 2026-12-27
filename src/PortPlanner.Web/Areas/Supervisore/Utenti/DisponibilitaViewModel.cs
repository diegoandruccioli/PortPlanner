using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class DisponibilitaViewModel
    {
        [Display(Name = "Lavoratore")]
        public Guid Id { get; set; }

        [Display(Name = "Settimana")]
        public DateOnly Settimana { get; set; }

        [Display(Name = "Giorni disponibili")]
        public DateOnly[] Disponibili { get; set; } = Array.Empty<DateOnly>();

        public DisponibilitaSettimanaQuery ToDisponibilitaSettimanaQuery(DateOnly oggi) => new()
        {
            DipendenteId = Id,
            InizioSettimana = Settimana,
            Oggi = oggi
        };

        // I giorni non modificabili restano come sono, qualunque cosa mandi il browser.
        public SalvaDisponibilitaCommand ToSalvaDisponibilitaCommand(DisponibilitaSettimanaDTO corrente, DateOnly oggi) => new()
        {
            DipendenteId = Id,
            InizioSettimana = Settimana,
            Oggi = oggi,
            Giorni = corrente.Giorni.Select(g => new DisponibilitaGiornoDTO
            {
                Data = g.Data, Disponibile = g.Modificabile ? Disponibili.Contains(g.Data) : g.Disponibile
            }).ToList()
        };
    }
}
