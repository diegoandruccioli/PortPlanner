using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Web.Areas.Dipendente.Disponibilita
{
    // Raccoglie i dati per la schermata mobile della disponibilità settimanale.
    public class IndexViewModel
    {
        private static readonly CultureInfo CulturaItaliana = CultureInfo.GetCultureInfo("it-IT");

        public string NomeCompleto { get; set; }
        public string Iniziali { get; set; }
        public DateOnly Oggi { get; set; }
        public DateOnly InizioSettimana { get; set; }
        public List<DisponibilitaGiornoDTO> Giorni { get; set; } = new();

        public int GiorniDisponibili => Giorni.Count(g => g.Disponibile);

        public bool ProssimaSettimana =>
            InizioSettimana == PortPlanner.Services.Disponibilita.DisponibilitaService.InizioSettimana(Oggi).AddDays(7);

        public string EtichettaSettimana =>
            $"{InizioSettimana.ToString("dd MMM", CulturaItaliana)} – {InizioSettimana.AddDays(6).ToString("dd MMM", CulturaItaliana)}";

        public string EtichettaGiorno(DateOnly data) =>
            data.ToString("ddd dd", CulturaItaliana).ToUpperInvariant();
    }
}
