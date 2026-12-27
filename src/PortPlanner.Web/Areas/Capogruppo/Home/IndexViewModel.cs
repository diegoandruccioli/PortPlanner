using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Gli indirizzi delle pagine raggiunte dalla Home. Arrivano da fuori, così il modello si prova senza avviare l'app.
    public class IndirizziHome
    {
        public Func<Guid, string> Sito { get; set; }
        public Func<Guid, string> Barca { get; set; }
        public Func<Guid, DateOnly, Slot, string> Slot { get; set; }
    }

    // La Live home del capogruppo: Vista Live, riquadri e griglia con la programmazione del suo team.
    [TypeScriptModule("Capogruppo.Home.Server")]
    public class HomeIndexViewModel
    {
        private static readonly CultureInfo Italiano = CultureInfo.GetCultureInfo("it-IT");

        public string UrlDati { get; set; }
        public List<SitoAdessoViewModel> SitiAdesso { get; set; }
        public PeriodoGrigliaViewModel Griglia { get; set; }

        // Vuoto se non ci sono turni in programma.
        public string ProssimoTurno { get; set; }

        // Vuoto se in questo momento il team non lavora.
        public string AdessoInTurno { get; set; }

        public List<DaPianificareViewModel> DaPianificare { get; set; }

        // Le finestre aperte sopra la Home: le disegna il server, non stanno nel JSON della pagina.
        [JsonIgnore]
        public GestioneBarcaDTO GestioneBarca { get; set; }

        [JsonIgnore]
        public LiveSitoViewModel LiveSito { get; set; }

        public void SetHome(HomeCapogruppoDTO home, IndirizziHome indirizzi)
        {
            var oggi = home.Giorni[0];

            SitiAdesso = home.Siti.Select(sito => new SitoAdessoViewModel
            {
                Sito = sito.Nome,
                Barca = sito.Barche.SingleOrDefault(b => b.Id == sito.Giorni[0].BarcaId)?.Nome,
                Url = indirizzi.Sito(sito.Id),
                Evidenziata = sito.TeamAlLavoroAdesso,
                Etichetta = sito.TeamAlLavoroAdesso ? "Il tuo team" : null
            }).ToList();
            Griglia = Periodo(home, oggi, indirizzi);
            ProssimoTurno = home.ProssimoTurno is { } prossimo
                ? $"{GiornoCompleto(prossimo.Data)} · {Orario(prossimo.Slot)} · {Posti(prossimo)}"
                : null;
            AdessoInTurno = home.AdessoInTurno is { } adesso
                ? $"{Posti(adesso)} ({Orario(adesso.Slot)})"
                : null;
            DaPianificare = home.DaPianificare.Select(d => new DaPianificareViewModel
            {
                Testo = $"{d.Barca} · {d.SlotDaScegliere} slot da scegliere",
                Url = indirizzi.Barca(d.BarcaId)
            }).ToList();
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
                    Barre = sito.Barche.Select(barca => (BarraGrigliaViewModel)BarraCapogruppoViewModel.Crea(
                        barca, sito.Giorni.Select(g => g.BarcaId).ToList(), indirizzi.Barca)).ToList(),
                    Celle = sito.Giorni.Select(giorno => Cella(sito, giorno, indirizzi)).ToList()
                }).ToList()
            };
        }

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
            var (icona, url) = segmento.Stato switch
            {
                StatoSegmento.Scelto => ("fa-check", indirizzi.Slot(barcaId, data, segmento.Slot)),
                StatoSegmento.Imposto => ("fa-shield-halved", indirizzi.Slot(barcaId, data, segmento.Slot)),
                StatoSegmento.DaScegliere => ("fa-plus", indirizzi.Barca(barcaId)),
                StatoSegmento.NonLavorativo => ("fa-ban", (string)null),
                _ => ((string)null, (string)null)
            };

            return new SegmentoViewModel
            {
                Stato = TestiStatoSlot.Codice(segmento.Stato),
                Icona = icona,
                Sigla = TestiStatoSlot.Sigla(segmento.AltroTeam),
                Descrizione = $"{dove}, {Orario(segmento.Slot)}: {TestiStatoSlot.Testo(segmento.Stato, segmento.AltroTeam)}",
                Url = url
            };
        }

        // Il JSON finisce dentro un tag script: i caratteri dell'HTML vanno scritti come codici.
        public string ToJson() => JsonPerPagina.Serializza(this);
    }

    [TypeScriptModule("Capogruppo.Home.Server")]
    public class DaPianificareViewModel
    {
        public string Testo { get; set; }
        public string Url { get; set; }
    }

    [TypeScriptModule("Capogruppo.Home.Server")]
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
