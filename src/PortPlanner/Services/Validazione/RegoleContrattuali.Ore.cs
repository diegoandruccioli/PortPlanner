using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Validazione
{
    // Quello che serve sapere del contratto per le regole su ore e riposi.
    public class DatiContratto
    {
        public TipoContratto Tipo { get; set; }
        public int? OreSettimanali { get; set; }
        public int StraordinariPregressi { get; set; }
        public int? AnnoStraordinariPregressi { get; set; }
        public DateOnly? DataCambioContratto { get; set; }
    }

    // Ore settimanali, straordinari, riposo settimanale e lavoro notturno.
    // Valgono solo per chi è a contratto: per i chiamati nessuna di queste produce avvisi.
    public static partial class RegoleContrattuali
    {
        public const int GiorniDellaFinestra = 14;
        public const int RiposiPerFinestra = 2;

        // Un riposo settimanale sono 24 ore, più le 11 di riposo giornaliero.
        public const int OreDiUnRiposoSettimanale = 35;
        private const int OreMinimeDelRiposoNellaFinestra = 24;

        public const int GiorniConsecutiviMassimi = 10;
        public const int MediaNotturnaMassima = 8;

        // Il limite annuo di straordinari dipende dall'orario settimanale (CCNL porti, art. 8).
        public static int LimiteStraordinari(int oreSettimanali) => oreSettimanali <= 36 ? 300 : 250;

        public static int OreNellaSettimana(IEnumerable<(DateOnly Data, Slot Slot)> turni, DateOnly data)
        {
            var lunedi = data.InizioSettimana();
            return turni.Distinct().Count(t => t.Data.InizioSettimana() == lunedi) * SlotExtensions.OreDiUnoSlot;
        }

        // Per ogni turno, le ore che superano il monte della sua settimana. Contano nella data del turno,
        // quindi in una settimana a cavallo di due anni finiscono nell'anno giusto.
        public static List<(DateOnly Data, int Ore)> Straordinari(IEnumerable<(DateOnly Data, Slot Slot)> turni, int oreSettimanali)
        {
            var risultato = new List<(DateOnly, int)>();
            foreach (var settimana in turni.Distinct().GroupBy(t => t.Data.InizioSettimana()))
            {
                var totale = 0;
                foreach (var turno in settimana.OrderBy(t => OraAssoluta(t.Data, t.Slot)))
                {
                    totale += SlotExtensions.OreDiUnoSlot;
                    var oltre = Math.Min(SlotExtensions.OreDiUnoSlot, totale - oreSettimanali);
                    if (oltre > 0)
                        risultato.Add((turno.Data, oltre));
                }
            }
            return risultato;
        }

        // Il saldo iniziale più quello calcolato dai turni dell'anno.
        public static int StraordinariNellAnno(DatiContratto contratto, IEnumerable<(DateOnly Data, Slot Slot)> turni, int anno)
        {
            if (contratto.Tipo != TipoContratto.AContratto)
                return 0;

            var pregressi = contratto.AnnoStraordinariPregressi == anno ? contratto.StraordinariPregressi : 0;
            return pregressi + Straordinari(contratto, turni).Where(s => s.Data.Year == anno).Sum(s => s.Ore);
        }

        // Conta gli straordinari dal monte attuale e esclude i turni precedenti all'ultimo cambio.
        public static List<(DateOnly Data, int Ore)> Straordinari(DatiContratto contratto,
            IEnumerable<(DateOnly Data, Slot Slot)> turni)
        {
            if (contratto.Tipo != TipoContratto.AContratto)
                return new List<(DateOnly, int)>();

            var nelPeriodo = contratto.DataCambioContratto.HasValue
                ? turni.Where(t => t.Data >= contratto.DataCambioContratto.Value)
                : turni;
            return Straordinari(nelPeriodo, contratto.OreSettimanali.Value);
        }

        // Gli avvisi su ore e riposi causati dal turno indicato, dati gli altri turni della persona.
        public static List<AvvisoContrattualeDTO> ValutaOreERiposi(DatiContratto contratto,
            IEnumerable<(DateOnly Data, Slot Slot)> turniEsistenti, DateOnly data, Slot slot)
        {
            var avvisi = new List<AvvisoContrattualeDTO>();
            if (contratto.Tipo != TipoContratto.AContratto)
                return avvisi;

            var turni = turniEsistenti.Append((Data: data, Slot: slot)).Distinct().ToList();
            var monte = contratto.OreSettimanali.Value;

            var ore = OreNellaSettimana(turni, data);
            if (ore > monte)
            {
                var lunedi = data.InizioSettimana();
                avvisi.Add(NuovoAvviso(TipoAvviso.OreSettimanali,
                    $"{ore} h nella settimana {lunedi.GiornoMese()}–{lunedi.FineSettimana().GiornoMese()}: il contratto ne prevede {monte}"));

                // Il limite annuo si segnala solo se il turno è in una settimana che produce straordinario.
                var straordinari = StraordinariNellAnno(contratto, turni, data.Year);
                var limite = LimiteStraordinari(monte);
                if (straordinari > limite)
                    avvisi.Add(NuovoAvviso(TipoAvviso.StraordinariAnnui, TestoStraordinari(straordinari, data.Year, limite)));
            }

            AggiungiRiposoSettimanale(avvisi, turni, data);
            AggiungiLavoroNotturno(avvisi, turni, data);

            return avvisi;
        }

        public static string TestoStraordinari(int ore, int anno, int limite) =>
            $"{ore} h di straordinario nel {anno}: il limite è {limite}";

        // Le finestre mobili di 14 giorni che contengono la data: iniziano da 13 giorni prima fino alla data stessa.
        private static IEnumerable<DateOnly> InizioDelleFinestre(DateOnly data) =>
            Enumerable.Range(0, GiorniDellaFinestra).Select(i => data.AddDays(i - (GiorniDellaFinestra - 1)));

        private static void AggiungiRiposoSettimanale(List<AvvisoContrattualeDTO> avvisi,
            List<(DateOnly Data, Slot Slot)> turni, DateOnly data)
        {
            var giorni = turni.Select(t => t.Data).ToHashSet();

            var primo = data;
            while (giorni.Contains(primo.AddDays(-1))) primo = primo.AddDays(-1);
            var ultimo = data;
            while (giorni.Contains(ultimo.AddDays(1))) ultimo = ultimo.AddDays(1);

            var diFila = ultimo.DayNumber - primo.DayNumber + 1;
            if (diFila > GiorniConsecutiviMassimi)
            {
                avvisi.Add(NuovoAvviso(TipoAvviso.RiposoSettimanale,
                    $"{diFila} giorni di lavoro di fila ({primo.GiornoMese()}–{ultimo.GiornoMese()}): il massimo è {GiorniConsecutiviMassimi}"));
                return;
            }

            var pause = Pause(turni);
            foreach (var inizio in InizioDelleFinestre(data))
            {
                var da = (long)inizio.DayNumber * 24;
                var a = da + GiorniDellaFinestra * 24;

                // Una pausa vale un riposo ogni 35 h, purché almeno 24 per riposo cadano nella finestra:
                // così un fine settimana a cavallo del bordo non va perso.
                var riposi = pause.Sum(p =>
                {
                    var dentro = Math.Max(0, Math.Min(p.Fine, a) - Math.Max(p.Inizio, da));
                    return Math.Min((p.Fine - p.Inizio) / OreDiUnRiposoSettimanale, dentro / OreMinimeDelRiposoNellaFinestra);
                });

                if (riposi < RiposiPerFinestra)
                {
                    avvisi.Add(NuovoAvviso(TipoAvviso.RiposoSettimanale,
                        $"Meno di {RiposiPerFinestra} riposi di {OreDiUnRiposoSettimanale} h nei 14 giorni {inizio.GiornoMese()}–{inizio.AddDays(GiorniDellaFinestra - 1).GiornoMese()}"));
                    return;
                }
            }
        }

        // Gli intervalli senza lavoro, compresi quelli prima del primo turno e dopo l'ultimo.
        private static List<(long Inizio, long Fine)> Pause(List<(DateOnly Data, Slot Slot)> turni)
        {
            // Un margine largo basta a rappresentare "nessun turno" prima e dopo.
            const long margine = 24 * 366;

            var inizi = turni.Select(t => OraAssoluta(t.Data, t.Slot)).OrderBy(o => o).ToList();
            var pause = new List<(long, long)>();
            var finePrecedente = inizi[0] - margine;

            foreach (var inizio in inizi)
            {
                if (inizio > finePrecedente)
                    pause.Add((finePrecedente, inizio));
                finePrecedente = inizio + SlotExtensions.OreDiUnoSlot;
            }

            pause.Add((finePrecedente, finePrecedente + margine));
            return pause;
        }

        // È lavoratore notturno chi nel periodo ha un turno 0-6: è l'unico slot con almeno 3 ore tra le 22 e le 6.
        private static void AggiungiLavoroNotturno(List<AvvisoContrattualeDTO> avvisi,
            List<(DateOnly Data, Slot Slot)> turni, DateOnly data)
        {
            foreach (var inizio in InizioDelleFinestre(data))
            {
                var fine = inizio.AddDays(GiorniDellaFinestra - 1);
                var nellaFinestra = turni.Where(t => t.Data >= inizio && t.Data <= fine).ToList();
                if (nellaFinestra.All(t => t.Slot != Slot.Dalle0Alle6))
                    continue;

                // La media si fa sui soli giorni lavorati: i riposi non entrano nel calcolo.
                var media = (decimal)nellaFinestra.Count * SlotExtensions.OreDiUnoSlot / nellaFinestra.Select(t => t.Data).Distinct().Count();
                if (media > MediaNotturnaMassima)
                {
                    var mediaScritta = media.ToString("0.#", CultureInfo.GetCultureInfo("it-IT"));
                    avvisi.Add(NuovoAvviso(TipoAvviso.LavoroNotturno,
                        $"Lavoratore notturno: media di {mediaScritta} h nelle 24 nei 14 giorni {inizio.GiornoMese()}–{fine.GiornoMese()}, il massimo è {MediaNotturnaMassima}"));
                    return;
                }
            }
        }
    }
}
