using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Infrastructure;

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
        public List<GiornoViewModel> Giorni { get; set; } = new();

        public int GiorniDisponibili => Giorni.Count(g => g.Disponibile);

        public bool ProssimaSettimana =>
            InizioSettimana == Oggi.InizioSettimana().AddDays(7);

        public string EtichettaSettimana =>
            $"{InizioSettimana.ToString("dd MMM", CulturaItaliana)} – {InizioSettimana.AddDays(6).ToString("dd MMM", CulturaItaliana)}";

        public string EtichettaGiorno(DateOnly data) =>
            data.ToString("ddd dd", CulturaItaliana).ToUpperInvariant();

        public void SetSettimana(DisponibilitaSettimanaDTO settimana)
        {
            InizioSettimana = settimana.InizioSettimana;
            Giorni = settimana.Giorni.Select(g => new GiornoViewModel(g)).ToList();
        }

        public SalvaDisponibilitaCommand ToSalvaDisponibilitaCommand(Guid dipendenteId, DateOnly oggi) => new()
        {
            DipendenteId = dipendenteId,
            InizioSettimana = InizioSettimana,
            Oggi = oggi,
            Giorni = Giorni.Select(g => new DisponibilitaGiornoDTO
            {
                Data = g.Data,
                Disponibile = g.Disponibile
            }).ToList()
        };
    }

    // Riga di un giorno nel form della disponibilità.
    public class GiornoViewModel
    {
        public GiornoViewModel()
        {
        }

        public GiornoViewModel(DisponibilitaGiornoDTO giorno)
        {
            Data = giorno.Data;
            Disponibile = giorno.Disponibile;
            HaTurno = giorno.HaTurno;
            HaAssenzaApprovata = giorno.HaAssenzaApprovata;
            GiornoPassato = giorno.GiornoPassato;
        }

        public DateOnly Data { get; set; }
        public bool Disponibile { get; set; }
        public bool HaTurno { get; set; }
        public bool HaAssenzaApprovata { get; set; }
        public bool GiornoPassato { get; set; }
    }
}
