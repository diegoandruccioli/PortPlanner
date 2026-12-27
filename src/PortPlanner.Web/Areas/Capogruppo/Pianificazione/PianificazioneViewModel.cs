using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Areas.Supervisore;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Gli indirizzi delle pagine raggiunte dalla Pianificazione. Arrivano da fuori, così il modello si prova senza avviare l'app.
    public class IndirizziPianificazione
    {
        public Func<Guid, DateOnly, Slot, string> Slot { get; set; }
        public Func<Guid, string> Barca { get; set; }
        public Func<DateOnly, string> Periodo { get; set; }
    }

    // La Pianificazione del capogruppo: 31 giorni di tutti i siti, con la sola programmazione del suo team.
    // La disegna il componente pp-pianificazione, lo stesso del supervisore.
    public class PianificazioneViewModel
    {
        // Nell'indirizzo: il primo giorno del periodo, per esempio ?dal=2026-11-17.
        public const string ParametroPeriodo = "dal";

        // Un primo giorno fuori da questi limiti non si segue: si riparte da oggi.
        private static readonly DateOnly Minimo = new(2000, 1, 1);
        private static readonly DateOnly Massimo = new(2100, 1, 1);

        // Il primo giorno chiesto nell'indirizzo, così com'è arrivato.
        [JsonIgnore]
        public string Dal { get; set; }

        public string Periodo { get; set; }
        public List<ColonnaGrigliaViewModel> Colonne { get; set; }
        public List<SitoPianificazioneViewModel> Siti { get; set; }

        // Il periodo precedente e quello successivo, e il ritorno a oggi se non si è già lì.
        public string Precedente { get; set; }
        public string Successivo { get; set; }
        public string Oggi { get; set; }

        // Il primo giorno chiesto nell'indirizzo, se valido; altrimenti oggi.
        public static DateOnly Inizio(string dal, DateOnly oggi) =>
            DateOnly.TryParseExact(dal, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
                && data >= Minimo && data <= Massimo
                ? data
                : oggi;

        public PianificazioneCapogruppoQuery ToPianificazioneCapogruppoQuery(Guid teamId, DateOnly oggi, DateTimeOffset istante) =>
            new()
            {
                TeamId = teamId,
                Da = Inizio(Dal, oggi),
                Giorni = GrigliaViewModel.GiorniPianificazione,
                Istante = istante,
                ConAnomalie = true
            };

        public void SetPianificazione(PianificazioneCapogruppoDTO pianificazione, DateOnly oggi,
            string nomeTeam, IndirizziPianificazione indirizzi)
        {
            var inizio = pianificazione.Giorni[0];
            var giorni = new GrigliaDTO { Giorni = pianificazione.Giorni };

            Periodo = GrigliaViewModel.Periodo(giorni);
            Colonne = GrigliaViewModel.Colonne(giorni, oggi);
            Siti = pianificazione.Siti.Select(sito => new SitoPianificazioneViewModel
            {
                Nome = sito.Nome,
                Barre = sito.Barche.Select(barca => (BarraGrigliaViewModel)BarraCapogruppoViewModel.Crea(
                    barca, sito.Giorni.Select(g => g.BarcaId).ToList(), indirizzi.Barca)).ToList(),
                Righe = Enum.GetValues<Slot>().Select(slot => new RigaSlotViewModel
                {
                    Orario = GrigliaViewModel.Fascia(slot),
                    Celle = sito.Giorni.Select(giorno => (CellaSlotViewModel)Cella(sito, giorno, slot, nomeTeam, indirizzi)).ToList()
                }).ToList()
            }).ToList();
            Precedente = indirizzi.Periodo(inizio.AddDays(-GrigliaViewModel.GiorniPianificazione));
            Successivo = indirizzi.Periodo(inizio.AddDays(GrigliaViewModel.GiorniPianificazione));
            Oggi = inizio == oggi ? null : indirizzi.Periodo(oggi);
        }

        private static CellaPianificazioneViewModel Cella(SitoPianificazioneCapogruppoDTO sito, GiornoPianificazioneCapogruppoDTO giorno,
            Slot slot, string nomeTeam, IndirizziPianificazione indirizzi)
        {
            var dove = GrigliaViewModel.Dove(sito.Nome, giorno.Data, slot);

            if (giorno.BarcaId is not { } barcaId)
                return new CellaPianificazioneViewModel { Stato = "vuoto", Descrizione = $"{dove}: sito libero", Anomalie = new() };

            var barca = sito.Barche.Single(b => b.Id == barcaId).Nome;
            var segmento = giorno.Segmenti.Single(s => s.Slot == slot);
            var cella = new CellaPianificazioneViewModel { Anomalie = segmento.Anomalie };
            string Descrizione(string testo) => $"{dove}, {barca}: {testo}";

            var frase = TestiStatoSlot.Testo(segmento.Stato, segmento.AltroTeam);
            cella.Stato = TestiStatoSlot.Codice(segmento.Stato);

            switch (segmento.Stato)
            {
                case StatoSegmento.Scelto:
                case StatoSegmento.Imposto:
                    var imposto = segmento.Stato == StatoSegmento.Imposto;
                    var stato = new List<string> { frase };
                    if (segmento.Anomalie.Count > 0)
                        stato.Add($"anomalie: {string.Join("; ", segmento.Anomalie)}");

                    cella.Team = TestiStatoSlot.Sigla(nomeTeam);
                    cella.DaSupervisore = imposto;
                    cella.Url = indirizzi.Slot(barcaId, giorno.Data, slot);
                    cella.Descrizione = Descrizione(string.Join(", ", stato));
                    break;
                case StatoSegmento.DaScegliere:
                    cella.Url = indirizzi.Barca(barcaId);
                    cella.Descrizione = Descrizione(frase);
                    break;
                case StatoSegmento.NonLavorativo:
                    cella.NonLavorativo = true;
                    cella.Descrizione = Descrizione(frase);
                    break;
                case StatoSegmento.AltroTeam:
                    cella.Team = TestiStatoSlot.Sigla(segmento.AltroTeam);
                    cella.Descrizione = Descrizione(frase);
                    break;
                default:
                    cella.Descrizione = Descrizione(frase);
                    break;
            }

            return cella;
        }

        public string ToJson() => JsonPerPagina.Serializza(this);
    }

    public class CellaPianificazioneViewModel : CellaSlotViewModel
    {
        // scelto, imposto, da-scegliere, non-lavorativo, altro-team o vuoto.
        public string Stato { get; set; }
    }
}
