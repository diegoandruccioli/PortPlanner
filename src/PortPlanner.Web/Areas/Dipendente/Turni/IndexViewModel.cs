using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Turni;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Modello della schermata Turni: raccoglie identità, contratto e turni di oggi e dei giorni successivi.
    public class IndexViewModel
    {
        private static readonly CultureInfo CulturaItaliana = CultureInfo.GetCultureInfo("it-IT");

        public string NomeCompleto { get; set; }
        public string Iniziali { get; set; }
        public DateOnly Oggi { get; set; }
        public bool AChiamata { get; set; }
        public List<TurnoDipendenteDTO> TurniOggi { get; set; } = new();
        public List<TurniDipendenteGiornoDTO> ProssimiTurni { get; set; } = new();

        public string EtichettaOggi => Oggi.ToString("ddd dd MMM", CulturaItaliana);

        public string EtichettaGiorno(DateOnly data) =>
            data.ToString("ddd dd MMM", CulturaItaliana).ToUpperInvariant();

        // Oggi va impostato prima: separa i turni di oggi da quelli successivi.
        public void SetTurni(TurniDipendenteDTO dati)
        {
            AChiamata = dati.TipoContratto == TipoContratto.AChiamata;
            TurniOggi = dati.Giorni.SingleOrDefault(g => g.Data == Oggi)?.Turni ?? new();
            ProssimiTurni = dati.Giorni.Where(g => g.Data > Oggi).ToList();
        }
    }
}
