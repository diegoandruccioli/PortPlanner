using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Areas.Supervisore;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Gli indirizzi delle pagine raggiunte dalla Pianificazione. Arrivano da fuori, così il modello si prova senza avviare l'app.
    public record IndirizziPianificazione(
        Func<Guid, DateOnly, Slot, string> Slot,
        Func<Guid, string> Barca,
        Func<DateOnly, string> Periodo);

    // La Pianificazione del capogruppo: 31 giorni di tutti i siti, con la sola programmazione del suo team.
    // La disegna il componente pp-pianificazione, lo stesso del supervisore.
    public class PianificazioneViewModel
    {
        // Il numero di giorni mostrati: un mese, come per il supervisore.
        public const int Giorni = 31;

        // Nell'indirizzo: il primo giorno del periodo, per esempio ?dal=2026-11-17.
        public const string ParametroPeriodo = "dal";

        // Un primo giorno fuori da questi limiti non si segue: si riparte da oggi.
        private static readonly DateOnly Minimo = new(2000, 1, 1);
        private static readonly DateOnly Massimo = new(2100, 1, 1);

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

        public static PianificazioneViewModel Crea(PianificazioneCapogruppoDTO pianificazione, DateOnly oggi,
            string nomeTeam, IndirizziPianificazione indirizzi)
        {
            var inizio = pianificazione.Giorni[0];
            var giorni = new GrigliaDTO { Giorni = pianificazione.Giorni };

            return new PianificazioneViewModel
            {
                Periodo = GrigliaViewModel.Periodo(giorni),
                Colonne = GrigliaViewModel.Colonne(giorni, oggi),
                Siti = pianificazione.Siti.Select(sito => new SitoPianificazioneViewModel
                {
                    Nome = sito.Nome,
                    Barre = sito.Barche.Select(barca => (BarraGrigliaViewModel)Barra(sito, barca, indirizzi)).ToList(),
                    Righe = Enum.GetValues<Slot>().Select(slot => new RigaSlotViewModel
                    {
                        Orario = $"{slot.OraInizio()} - {slot.OraFine()}",
                        Celle = sito.Giorni.Select(giorno => (CellaSlotViewModel)Cella(sito, giorno, slot, nomeTeam, indirizzi)).ToList()
                    }).ToList()
                }).ToList(),
                Precedente = indirizzi.Periodo(inizio.AddDays(-Giorni)),
                Successivo = indirizzi.Periodo(inizio.AddDays(Giorni)),
                Oggi = inizio == oggi ? null : indirizzi.Periodo(oggi)
            };
        }

        // Solo la barca gestita dal team si apre; le altre sono grigie.
        private static BarraPianificazioneViewModel Barra(SitoPianificazioneCapogruppoDTO sito, BarcaCapogruppoDTO barca,
            IndirizziPianificazione indirizzi) => new()
        {
            Etichetta = barca.GestitaDalTeam ? $"{barca.Nome} · Gestisci tu" : barca.Nome,
            Inizio = sito.Giorni.FindIndex(g => g.BarcaId == barca.Id),
            Durata = sito.Giorni.Count(g => g.BarcaId == barca.Id),
            Url = barca.GestitaDalTeam ? indirizzi.Barca(barca.Id) : null,
            Secondaria = barca.GestitaDalTeam == false
        };

        private static CellaPianificazioneViewModel Cella(SitoPianificazioneCapogruppoDTO sito, GiornoPianificazioneCapogruppoDTO giorno,
            Slot slot, string nomeTeam, IndirizziPianificazione indirizzi)
        {
            var dove = $"{sito.Nome}, {GrigliaViewModel.Etichetta(giorno.Data)}, {slot.OraInizio()} - {slot.OraFine()}";

            if (giorno.BarcaId is not { } barcaId)
                return new CellaPianificazioneViewModel { Stato = "vuoto", Descrizione = $"{dove}: sito libero", Anomalie = new() };

            var barca = sito.Barche.Single(b => b.Id == barcaId).Nome;
            var segmento = giorno.Segmenti.Single(s => s.Slot == slot);
            var cella = new CellaPianificazioneViewModel { Anomalie = segmento.Anomalie };
            string Descrizione(string testo) => $"{dove}, {barca}: {testo}";

            switch (segmento.Stato)
            {
                case StatoSegmento.Scelto:
                case StatoSegmento.Imposto:
                    var imposto = segmento.Stato == StatoSegmento.Imposto;
                    var stato = new List<string> { imposto ? "imposto dal supervisore" : "lavori, scelto da te" };
                    if (segmento.Anomalie.Count > 0)
                        stato.Add($"anomalie: {string.Join("; ", segmento.Anomalie)}");

                    cella.Stato = imposto ? "imposto" : "scelto";
                    cella.Team = Sigla(nomeTeam);
                    cella.DaSupervisore = imposto;
                    cella.Url = indirizzi.Slot(barcaId, giorno.Data, slot);
                    cella.Descrizione = Descrizione(string.Join(", ", stato));
                    break;
                case StatoSegmento.DaScegliere:
                    cella.Stato = "da-scegliere";
                    cella.Url = indirizzi.Barca(barcaId);
                    cella.Descrizione = Descrizione("da scegliere");
                    break;
                case StatoSegmento.NonLavorativo:
                    cella.Stato = "non-lavorativo";
                    cella.NonLavorativo = true;
                    cella.Descrizione = Descrizione("non lavori");
                    break;
                case StatoSegmento.AltroTeam:
                    cella.Stato = "altro-team";
                    cella.Team = Sigla(segmento.AltroTeam);
                    cella.Descrizione = Descrizione($"occupato dal {segmento.AltroTeam}");
                    break;
                default:
                    cella.Stato = "vuoto";
                    cella.Descrizione = Descrizione("niente per il tuo team");
                    break;
            }

            return cella;
        }

        // Le celle sono strette: "Team 2" diventa "T2".
        private static string Sigla(string team) =>
            team != null && team.StartsWith("Team ") ? $"T{team["Team ".Length..]}" : team;

        public string ToJson() => JsonPerPagina.Serializza(this);
    }

    // Quello che la barra ha in più rispetto a quella del supervisore: le barche di altri sono grigie.
    public class BarraPianificazioneViewModel : BarraGrigliaViewModel
    {
        public bool Secondaria { get; set; }
    }

    public class CellaPianificazioneViewModel : CellaSlotViewModel
    {
        // scelto, imposto, da-scegliere, non-lavorativo, altro-team o vuoto.
        public string Stato { get; set; }
    }
}
