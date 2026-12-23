using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Validazione
{
    // Le spiegazioni delle righe del modal "Vincoli contrattuali" quando non ci sono avvisi.
    public static partial class RegoleContrattuali
    {

        // Il riposo più corto tra due blocchi di lavoro che toccano la settimana.
        public static string FraseRiposoGiornaliero(IEnumerable<(DateOnly Data, Slot Slot)> turni, DateOnly data)
        {
            var lunedi = data.InizioSettimana();
            var blocchi = CreaBlocchi(turni.Distinct().OrderBy(t => OraAssoluta(t.Data, t.Slot)).ToList());

            var riposi = blocchi.Zip(blocchi.Skip(1), (prima, dopo) =>
                    (Fine: prima.Turni[prima.Turni.Count - 1], Inizio: dopo.Turni[0], Ore: dopo.Inizio - prima.Fine))
                .Where(r => r.Fine.Data.InizioSettimana() == lunedi || r.Inizio.Data.InizioSettimana() == lunedi)
                .OrderBy(r => r.Ore)
                .ToList();

            if (riposi.Count == 0)
                return "Nessun riposo tra due turni da misurare in questa settimana.";

            var minimo = riposi[0];
            return $"{TurnoBreve(minimo.Fine)} e {TurnoBreve(minimo.Inizio)}: {minimo.Ore} h di riposo.";
        }

        // I giorni liberi della settimana e la serie più lunga di giorni lavorati che la tocca.
        public static string FraseRiposoSettimanale(IEnumerable<(DateOnly Data, Slot Slot)> turni, DateOnly data)
        {
            var lunedi = data.InizioSettimana();
            var settimana = Enumerable.Range(0, 7).Select(i => lunedi.AddDays(i)).ToList();
            var lavorati = turni.Select(t => t.Data).ToHashSet();

            var liberi = settimana.Where(g => lavorati.Contains(g) == false).Select(GiornoBreve).ToList();
            var testoLiberi = liberi.Count > 0
                ? $"Senza turni: {string.Join(", ", liberi)}"
                : "Nessun giorno senza turni nella settimana";

            var serie = 0;
            foreach (var giorno in settimana.Where(lavorati.Contains))
            {
                var primo = giorno;
                while (lavorati.Contains(primo.AddDays(-1))) primo = primo.AddDays(-1);
                var ultimo = giorno;
                while (lavorati.Contains(ultimo.AddDays(1))) ultimo = ultimo.AddDays(1);
                serie = Math.Max(serie, ultimo.DayNumber - primo.DayNumber + 1);
            }

            return $"{testoLiberi}; al massimo {serie} {(serie == 1 ? "giorno" : "giorni")} di lavoro di fila.";
        }

        // I giorni della settimana con più di un turno, con le fasce orarie di ciascuno.
        public static List<(DateOnly Data, List<Slot> Slot)> GiorniConPiuTurni(
            IEnumerable<(DateOnly Data, Slot Slot)> turni, DateOnly data)
        {
            var lunedi = data.InizioSettimana();
            return turni
                .Where(t => t.Data >= lunedi && t.Data <= lunedi.FineSettimana())
                .Distinct()
                .GroupBy(t => t.Data)
                .Where(g => g.Count() > 1)
                .OrderBy(g => g.Key)
                .Select(g => (g.Key, g.Select(t => t.Slot).OrderBy(s => s).ToList()))
                .ToList();
        }

        // I giorni della settimana con almeno un turno e senza disponibilità dichiarata.
        public static List<DateOnly> GiorniSenzaDisponibilita(IEnumerable<(DateOnly Data, Slot Slot)> turni,
            DateOnly data, ISet<DateOnly> giorniDisponibili)
        {
            var lunedi = data.InizioSettimana();
            var disponibili = giorniDisponibili ?? new HashSet<DateOnly>();
            return turni
                .Where(t => t.Data >= lunedi && t.Data <= lunedi.FineSettimana())
                .Select(t => t.Data)
                .Distinct()
                .Where(g => disponibili.Contains(g) == false)
                .OrderBy(g => g)
                .ToList();
        }

        public static string FraseUnTurnoAlGiorno(IEnumerable<(DateOnly Data, Slot Slot)> turni, DateOnly data)
        {
            var giorni = GiorniConPiuTurni(turni, data);
            if (giorni.Count == 0)
                return "Al massimo un turno per giorno in questa settimana.";

            return string.Join(" ", giorni.Select(g =>
                $"{GiornoBreve(g.Data)} · {string.Join(" e ", g.Slot.Select(s => $"{s.OraInizio()}–{s.OraFine()}"))}: " +
                $"{(g.Slot.Count == 2 ? "due" : g.Slot.Count.ToString())} turni nello stesso giorno."));
        }

        public static string FraseDisponibilita(IEnumerable<(DateOnly Data, Slot Slot)> turni, DateOnly data,
            ISet<DateOnly> giorniDisponibili)
        {
            var giorni = GiorniSenzaDisponibilita(turni, data, giorniDisponibili);
            return giorni.Count == 0
                ? "Disponibilità dichiarata in tutti i giorni con turno."
                : $"Non dichiarata per {string.Join(", ", giorni.Select(GiornoBreve))}.";
        }

        private static string GiornoBreve(DateOnly data) => $"{data.AbbreviazioneGiorno()} {data.Day}";

        private static string TurnoBreve((DateOnly Data, Slot Slot) turno) =>
            $"{GiornoBreve(turno.Data)} · {turno.Slot.OraInizio()}–{turno.Slot.OraFine()}";
    }
}
