using PortPlanner.Infrastructure;

namespace PortPlanner.Tests
{
    // Le festività nazionali italiane e i giorni non feriali delle griglie (D39).
    public class CalendarioTests
    {
        [Theory]
        [InlineData(2026, 1, 1, "Capodanno")]
        [InlineData(2026, 1, 6, "Epifania")]
        [InlineData(2026, 4, 25, "Festa della Liberazione")]
        [InlineData(2026, 5, 1, "Festa del Lavoro")]
        [InlineData(2026, 6, 2, "Festa della Repubblica")]
        [InlineData(2026, 8, 15, "Ferragosto")]
        [InlineData(2026, 11, 1, "Ognissanti")]
        [InlineData(2026, 12, 8, "Immacolata Concezione")]
        [InlineData(2026, 12, 25, "Natale")]
        [InlineData(2026, 12, 26, "Santo Stefano")]
        public void Le_festivita_fisse_hanno_il_loro_nome(int anno, int mese, int giorno, string nome)
        {
            Assert.True(Calendario.EFestivo(new DateOnly(anno, mese, giorno), out var trovato));
            Assert.Equal(nome, trovato);
        }

        [Theory]
        [InlineData(2026, 4, 5, 4, 6)]
        [InlineData(2027, 3, 28, 3, 29)]
        [InlineData(2028, 4, 16, 4, 17)]
        [InlineData(2029, 4, 1, 4, 2)]
        public void Pasqua_e_il_lunedi_dell_angelo_si_calcolano_ogni_anno(int anno, int meseP, int giornoP, int meseL, int giornoL)
        {
            Assert.True(Calendario.EFestivo(new DateOnly(anno, meseP, giornoP), out var pasqua));
            Assert.Equal("Pasqua", pasqua);
            Assert.True(Calendario.EFestivo(new DateOnly(anno, meseL, giornoL), out var lunedi));
            Assert.Equal("Lunedì dell'Angelo", lunedi);
        }

        [Theory]
        [InlineData(2026, 4, 4)]
        [InlineData(2026, 4, 7)]
        [InlineData(2026, 12, 24)]
        [InlineData(2026, 12, 27)]
        [InlineData(2026, 11, 2)]
        public void I_giorni_normali_non_sono_festivi(int anno, int mese, int giorno)
        {
            Assert.False(Calendario.EFestivo(new DateOnly(anno, mese, giorno), out var nome));
            Assert.Null(nome);
        }

        [Theory]
        [InlineData(2026, 12, 12, true)]   // sabato
        [InlineData(2026, 12, 13, true)]   // domenica
        [InlineData(2026, 12, 14, false)]  // lunedì
        [InlineData(2026, 12, 25, true)]   // venerdì, Natale
        [InlineData(2026, 4, 6, true)]     // lunedì, Lunedì dell'Angelo
        [InlineData(2026, 12, 18, false)]  // venerdì
        public void Non_feriale_e_sabato_domenica_o_festivo(int anno, int mese, int giorno, bool atteso)
        {
            Assert.Equal(atteso, Calendario.ENonFeriale(new DateOnly(anno, mese, giorno)));
        }
    }
}
