using System;
using System.Collections.Generic;

namespace PortPlanner.Infrastructure
{
    // Le festività nazionali italiane e i giorni non feriali delle griglie (D39).
    // Il patrono del porto non è incluso: è un punto aperto.
    public static class Calendario
    {
        private static readonly Dictionary<(int Mese, int Giorno), string> Fisse = new()
        {
            [(1, 1)] = "Capodanno",
            [(1, 6)] = "Epifania",
            [(4, 25)] = "Festa della Liberazione",
            [(5, 1)] = "Festa del Lavoro",
            [(6, 2)] = "Festa della Repubblica",
            [(8, 15)] = "Ferragosto",
            [(11, 1)] = "Ognissanti",
            [(12, 8)] = "Immacolata Concezione",
            [(12, 25)] = "Natale",
            [(12, 26)] = "Santo Stefano"
        };

        // Il nome della festa se la data è una festività nazionale, altrimenti nullo.
        public static bool EFestivo(DateOnly data, out string nome)
        {
            if (Fisse.TryGetValue((data.Month, data.Day), out nome))
                return true;

            var pasqua = Pasqua(data.Year);
            nome = data == pasqua ? "Pasqua" : data == pasqua.AddDays(1) ? "Lunedì dell'Angelo" : null;
            return nome != null;
        }

        // Sabato, domenica o festivo: i giorni che le griglie colorano.
        public static bool ENonFeriale(DateOnly data) =>
            data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || EFestivo(data, out _);

        // Algoritmo di Meeus, Jones e Butcher per la Pasqua del calendario gregoriano.
        private static DateOnly Pasqua(int anno)
        {
            var a = anno % 19;
            var b = anno / 100;
            var c = anno % 100;
            var d = b / 4;
            var e = b % 4;
            var f = (b + 8) / 25;
            var g = (b - f + 1) / 3;
            var h = (19 * a + b - d - g + 15) % 30;
            var i = c / 4;
            var k = c % 4;
            var l = (32 + 2 * e + 2 * i - h - k) % 7;
            var m = (a + 11 * h + 22 * l) / 451;
            var mese = (h + l - 7 * m + 114) / 31;
            var giorno = (h + l - 7 * m + 114) % 31 + 1;
            return new DateOnly(anno, mese, giorno);
        }
    }
}
