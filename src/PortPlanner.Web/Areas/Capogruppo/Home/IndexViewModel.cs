using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Gli indirizzi delle pagine raggiunte dalla Home. Arrivano da fuori, così il modello si prova senza avviare l'app.
    public record IndirizziHome(
        Func<Guid, string> Sito,
        Func<Guid, string> Barca,
        Func<Guid, DateOnly, Slot, string> Slot);

    // La Live home del capogruppo: Vista Live, riquadri e griglia con la programmazione del suo team.
    public class IndexViewModel
    {
        private static readonly CultureInfo Italiano = CultureInfo.GetCultureInfo("it-IT");

        public List<SitoAdessoViewModel> SitiAdesso { get; set; }
        public PeriodoGrigliaViewModel Griglia { get; set; }

        // Vuoto se non ci sono turni in programma.
        public string ProssimoTurno { get; set; }

        // Vuoto se in questo momento il team non lavora.
        public string AdessoInTurno { get; set; }

        public List<DaPianificareViewModel> DaPianificare { get; set; }

        public static IndexViewModel Crea(HomeCapogruppoDTO home, IndirizziHome indirizzi)
        {
            var oggi = home.Giorni[0];

            return new IndexViewModel
            {
                SitiAdesso = home.Siti.Select(sito => new SitoAdessoViewModel
                {
                    Sito = sito.Nome,
                    Barca = sito.Barche.SingleOrDefault(b => b.Id == sito.Giorni[0].BarcaId)?.Nome,
                    Url = indirizzi.Sito(sito.Id),
                    Evidenziata = sito.TeamAlLavoroAdesso,
                    Etichetta = sito.TeamAlLavoroAdesso ? "Il tuo team" : null
                }).ToList(),
                Griglia = Periodo(home, oggi, indirizzi),
                ProssimoTurno = home.ProssimoTurno is { } prossimo
                    ? $"{GiornoCompleto(prossimo.Data)} · {Orario(prossimo.Slot)} · {Posti(prossimo)}"
                    : null,
                AdessoInTurno = home.AdessoInTurno is { } adesso
                    ? $"{Posti(adesso)} ({Orario(adesso.Slot)})"
                    : null,
                DaPianificare = home.DaPianificare.Select(d => new DaPianificareViewModel(
                    $"{d.Barca} · {d.SlotDaScegliere} slot da scegliere", indirizzi.Barca(d.BarcaId))).ToList()
            };
        }

        // Per esempio "Gio 19 nov".
        private static string GiornoCompleto(DateOnly data) =>
            $"{GrigliaViewModel.Etichetta(data)} {data.ToString("MMM", Italiano)}";

        private static string Orario(Slot slot) => $"{slot.OraInizio()} – {slot.OraFine()}";

        private static string Posti(TurnoDelTeamDTO turno) =>
            string.Join(", ", turno.Dove.Select(d => $"{d.Barca} · {d.Sito}"));

        private static PeriodoGrigliaViewModel Periodo(HomeCapogruppoDTO home, DateOnly oggi, IndirizziHome indirizzi)
        {
            // Periodo e intestazioni sono gli stessi delle altre griglie: dipendono solo dai giorni.
            var giorni = new GrigliaDTO { Giorni = home.Giorni };

            return new PeriodoGrigliaViewModel
            {
                Periodo = GrigliaViewModel.Periodo(giorni),
                Colonne = GrigliaViewModel.Colonne(giorni, oggi),
                Righe = home.Siti.Select(sito => (RigaGrigliaViewModel)new RigaCapogruppoViewModel
                {
                    Nome = sito.Nome,
                    Attenuata = sito.Attenuata,
                    Barre = sito.Barche.Select(barca => Barra(sito, barca, indirizzi)).ToList(),
                    Celle = sito.Giorni.Select(giorno => Cella(sito, giorno, indirizzi)).ToList()
                }).ToList()
            };
        }

        // Solo la barca gestita dal team si può aprire; le altre sono grigie.
        private static BarraGrigliaViewModel Barra(SitoCapogruppoDTO sito, BarcaCapogruppoDTO barca, IndirizziHome indirizzi) =>
            new BarraCapogruppoViewModel
            {
                Etichetta = barca.GestitaDalTeam ? $"{barca.Nome} · Gestisci tu" : barca.Nome,
                Inizio = sito.Giorni.FindIndex(g => g.BarcaId == barca.Id),
                Durata = sito.Giorni.Count(g => g.BarcaId == barca.Id),
                Url = barca.GestitaDalTeam ? indirizzi.Barca(barca.Id) : null,
                Secondaria = barca.GestitaDalTeam == false
            };

        private static CellaGrigliaViewModel Cella(SitoCapogruppoDTO sito, GiornoCapogruppoDTO giorno, IndirizziHome indirizzi)
        {
            var cella = new CellaCapogruppoViewModel { Segmenti = new() };
            var barca = sito.Barche.SingleOrDefault(b => b.Id == giorno.BarcaId);
            if (barca == null)
                return cella;

            var delTeam = giorno.Segmenti.Count(s => s.Stato is StatoSegmento.Scelto or StatoSegmento.Imposto);

            // Su una barca di altri, un giorno senza slot del team resta vuoto.
            if (barca.GestitaDalTeam == false && delTeam == 0)
                return cella;

            var daScegliere = giorno.Segmenti.Count(s => s.Stato == StatoSegmento.DaScegliere);
            var dove = $"{sito.Nome}, {barca.Nome}, {GrigliaViewModel.Etichetta(giorno.Data)}";

            cella.Segmenti = giorno.Segmenti.Select(s => Segmento(s, dove, barca.Id, giorno.Data, indirizzi)).ToList();
            cella.Riepilogo = delTeam == 0 ? "Nessuno slot" : $"{delTeam} slot";
            if (daScegliere > 0)
                cella.Riepilogo += $" · {daScegliere} da scegliere";

            return cella;
        }

        private static SegmentoViewModel Segmento(SegmentoDTO segmento, string dove, Guid barcaId, DateOnly data, IndirizziHome indirizzi)
        {
            var (stato, icona, testo, url) = segmento.Stato switch
            {
                StatoSegmento.Scelto => ("scelto", "fa-check", "lavori, scelto da te", indirizzi.Slot(barcaId, data, segmento.Slot)),
                StatoSegmento.Imposto => ("imposto", "fa-shield-halved", "imposto dal supervisore", indirizzi.Slot(barcaId, data, segmento.Slot)),
                StatoSegmento.DaScegliere => ("da-scegliere", "fa-plus", "da scegliere", indirizzi.Barca(barcaId)),
                StatoSegmento.NonLavorativo => ("non-lavorativo", "fa-ban", "non lavori", null),
                StatoSegmento.AltroTeam => ("altro-team", null, $"occupato dal {segmento.AltroTeam}", null),
                _ => ("vuoto", null, "niente per il tuo team", (string)null)
            };

            return new SegmentoViewModel
            {
                Stato = stato,
                Icona = icona,
                Sigla = segmento.AltroTeam?.Replace("Team ", "T"),
                Descrizione = $"{dove}, {Orario(segmento.Slot)}: {testo}",
                Url = url
            };
        }

        // Il JSON finisce dentro un tag script: i caratteri dell'HTML vanno scritti come codici.
        public string ToJson() => JsonPerPagina.Serializza(new { SitiAdesso, Griglia });
    }

    public record DaPianificareViewModel(string Testo, string Url);

    public class SitoAdessoViewModel
    {
        public string Sito { get; set; }

        // Vuoto se oggi il sito è libero.
        public string Barca { get; set; }

        public string Url { get; set; }
        public bool Evidenziata { get; set; }
        public string Etichetta { get; set; }
    }

    // Quello che la griglia del capogruppo ha in più rispetto a quella comune.
    public class RigaCapogruppoViewModel : RigaGrigliaViewModel
    {
        public bool Attenuata { get; set; }
    }

    public class BarraCapogruppoViewModel : BarraGrigliaViewModel
    {
        public bool Secondaria { get; set; }
    }

    public class CellaCapogruppoViewModel : CellaGrigliaViewModel
    {
        // Quattro, nell'ordine della giornata, oppure nessuno se nel giorno non c'è niente da mostrare.
        public List<SegmentoViewModel> Segmenti { get; set; }

        // Per esempio "1 slot · 2 da scegliere".
        public string Riepilogo { get; set; }
    }

    public class SegmentoViewModel
    {
        public string Stato { get; set; }
        public string Icona { get; set; }

        // Solo per gli slot di un altro team, per esempio "T1".
        public string Sigla { get; set; }

        public string Descrizione { get; set; }

        // Vuoto se lo slot non si apre.
        public string Url { get; set; }
    }
}
