using System;
using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Web.Areas
{
    // Preferenze di slot e disponibilità settimanale di un lavoratore.
    public class DisponibilitaLavoratoreViewModel
    {
        [Display(Name = "Lavoratore")]
        public Guid Id { get; set; }

        [Display(Name = "Modifica")]
        public bool Modifica { get; set; }

        public PreferenzeSlotDTO Preferenze { get; set; }

        [Display(Name = "Settimana corrente")]
        public DateOnly SettimanaCorrente { get; set; }

        // Solo per i lavoratori a chiamata.
        public DisponibilitaSettimanaDTO Settimana { get; set; }

        public void SetPreferenze(PreferenzeSlotDTO preferenze) => Preferenze = preferenze;

        public void SetSettimana(DisponibilitaSettimanaDTO settimana) => Settimana = settimana;
    }
}
