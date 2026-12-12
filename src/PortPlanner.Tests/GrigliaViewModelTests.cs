using PortPlanner.Domain;
using PortPlanner.Web.Areas;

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
    }
}
