using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Domain;

namespace PortPlanner.Services.Validazione
{
    // Le spiegazioni delle righe del modal "Vincoli contrattuali" quando non ci sono avvisi.
    public static partial class RegoleContrattuali
    {
        private static readonly string[] GiorniBrevi = { "Dom", "Lun", "Mar", "Mer", "Gio", "Ven", "Sab" };

        // Il riposo più corto tra due blocchi di lavoro che toccano la settimana.
        public static string FraseRiposoGiornaliero(IEnumerable<(DateOnly Data, Slot Slot)> turni, DateOnly data)
        {
            var lunedi = InizioSettimana(data);
            var blocchi = CreaBlocchi(turni.Distinct().OrderBy(t => OraAssoluta(t.Data, t.Slot)).ToList());

            var riposi = blocchi.Zip(blocchi.Skip(1), (prima, dopo) =>
                    (Fine: prima.Turni[prima.Turni.Count - 1], Inizio: dopo.Turni[0], Ore: dopo.Inizio - prima.Fine))
                .Where(r => InizioSettimana(r.Fine.Data) == lunedi || InizioSettimana(r.Inizio.Data) == lunedi)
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
            var lunedi = InizioSettimana(data);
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

        private static string GiornoBreve(DateOnly data) => $"{GiorniBrevi[(int)data.DayOfWeek]} {data.Day}";

        private static string TurnoBreve((DateOnly Data, Slot Slot) turno) =>
            $"{GiornoBreve(turno.Data)} · {turno.Slot.OraInizio()}–{turno.Slot.OraFine()}";
    }
}
