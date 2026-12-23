using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Areas;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    // I testi condivisi dalle griglie: l'orario dello slot e il «dove» di una cella della Pianificazione.
    public class GrigliaViewModelTests
    {
        private static readonly DateOnly Martedi17 = ContestoDiTest.Oggi;

        [Theory]
        [InlineData(Slot.Dalle0Alle6, "0 - 6")]
        [InlineData(Slot.Dalle6Alle12, "6 - 12")]
        [InlineData(Slot.Dalle12Alle18, "12 - 18")]
        [InlineData(Slot.Dalle18Alle24, "18 - 24")]
        public void La_fascia_ha_ora_di_inizio_e_di_fine_con_il_trattino_corto(Slot slot, string atteso)
        {
            Assert.Equal(atteso, GrigliaViewModel.Fascia(slot));
        }

        [Theory]
        [InlineData(Slot.Dalle0Alle6, "Sito 1, Mar 17, 0 - 6")]
        [InlineData(Slot.Dalle6Alle12, "Sito 1, Mar 17, 6 - 12")]
        [InlineData(Slot.Dalle12Alle18, "Sito 1, Mar 17, 12 - 18")]
        [InlineData(Slot.Dalle18Alle24, "Sito 1, Mar 17, 18 - 24")]
        public void Il_dove_unisce_sito_giorno_e_fascia(Slot slot, string atteso)
        {
            Assert.Equal(atteso, GrigliaViewModel.Dove("Sito 1", Martedi17, slot));
        }

        // Da lunedì 21 a domenica 27 dicembre 2026: il 25 (venerdì) e il 26 (sabato) sono festivi.
        private static List<ColonnaGrigliaViewModel> Settimana(DateOnly oggi) =>
            GrigliaViewModel.Colonne(new GrigliaDTO
            {
                Giorni = Enumerable.Range(0, 7).Select(i => new DateOnly(2026, 12, 21).AddDays(i)).ToList()
            }, oggi);

        [Fact]
        public void Le_colonne_non_feriali_sono_sabato_domenica_e_festivi()
        {
            var colonne = Settimana(Martedi17);

            Assert.Equal(new[] { false, false, false, false, true, true, true }, colonne.Select(c => c.NonFeriale));
        }

        [Fact]
        public void Solo_i_festivi_hanno_il_nome_della_festa_anche_se_cadono_di_sabato()
        {
            var colonne = Settimana(Martedi17);

            Assert.Equal(new[] { null, null, null, null, "Natale", "Santo Stefano", null }, colonne.Select(c => c.NomeFestivo));
        }

        [Fact]
        public void Oggi_resta_segnato_anche_in_un_giorno_non_feriale()
        {
            var colonne = Settimana(new DateOnly(2026, 12, 26));

            var oggi = Assert.Single(colonne, c => c.Oggi);
            Assert.True(oggi.NonFeriale);
            Assert.Equal("Santo Stefano", oggi.NomeFestivo);
        }
    }
}
