using System.Globalization;
using PortPlanner.Infrastructure;

namespace PortPlanner.Tests
{
    // Le estensioni sulle date: inizio settimana e testi brevi, con date fisse.
    public class DateOnlyExtensionsTests
    {
        private static readonly DateOnly Lunedi = new(2026, 11, 16);

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        public void InizioSettimana_DiOgniGiornoDellaSettimanaEIlLunedi(int giorniDalLunedi)
        {
            Assert.Equal(Lunedi, Lunedi.AddDays(giorniDalLunedi).InizioSettimana());
        }

        [Fact]
        public void InizioSettimana_DellaDomenicaEIlLunediPrecedente()
        {
            var domenica = new DateOnly(2026, 11, 22);

            Assert.Equal(DayOfWeek.Sunday, domenica.DayOfWeek);
            Assert.Equal(Lunedi, domenica.InizioSettimana());
        }

        [Fact]
        public void InizioSettimana_CambiaDiMeseEDiAnno()
        {
            Assert.Equal(new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 1).InizioSettimana());
            Assert.Equal(new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 2).InizioSettimana());
        }

        [Fact]
        public void InizioSettimana_ALimiteDelCalendarioNonVaInErrore()
        {
            Assert.Equal(DayOfWeek.Monday, DateOnly.MaxValue.InizioSettimana().DayOfWeek);
            Assert.Equal(DayOfWeek.Monday, DateOnly.MinValue.AddDays(6).InizioSettimana().DayOfWeek);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        [InlineData(6)]
        public void FineSettimana_DiOgniGiornoDellaSettimanaELaDomenica(int giorniDalLunedi)
        {
            var fine = Lunedi.AddDays(giorniDalLunedi).FineSettimana();

            Assert.Equal(new DateOnly(2026, 11, 22), fine);
            Assert.Equal(DayOfWeek.Sunday, fine.DayOfWeek);
        }

        [Fact]
        public void FineSettimana_CambiaDiMeseEDiAnno()
        {
            Assert.Equal(new DateOnly(2027, 1, 3), new DateOnly(2026, 12, 30).FineSettimana());
            Assert.Equal(new DateOnly(2026, 12, 6), new DateOnly(2026, 11, 30).FineSettimana());
        }

        [Fact]
        public void FineSettimana_DelPrimoGiornoDelCalendarioNonVaInErrore()
        {
            Assert.Equal(DayOfWeek.Sunday, DateOnly.MinValue.FineSettimana().DayOfWeek);
        }

        [Theory]
        [InlineData(2026, 11, 16, "16/11")]
        [InlineData(2026, 1, 5, "05/01")]
        [InlineData(2026, 12, 31, "31/12")]
        public void GiornoMese_HaDueCifreEIlSeparatoreDelloSlash(int anno, int mese, int giorno, string atteso)
        {
            Assert.Equal(atteso, new DateOnly(anno, mese, giorno).GiornoMese());
        }

        [Fact]
        public void GiornoMese_NonDipendeDallaCulturaCorrente()
        {
            var precedente = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("en-US");
                Assert.Equal("16/11", Lunedi.GiornoMese());
            }
            finally
            {
                CultureInfo.CurrentCulture = precedente;
            }
        }

        [Theory]
        [InlineData(0, "Lun")]
        [InlineData(1, "Mar")]
        [InlineData(2, "Mer")]
        [InlineData(3, "Gio")]
        [InlineData(4, "Ven")]
        [InlineData(5, "Sab")]
        [InlineData(6, "Dom")]
        public void AbbreviazioneGiorno_SegueIlGiornoDellaSettimana(int giorniDalLunedi, string atteso)
        {
            Assert.Equal(atteso, Lunedi.AddDays(giorniDalLunedi).AbbreviazioneGiorno());
        }

        [Theory]
        [InlineData(1, "gen")]
        [InlineData(2, "feb")]
        [InlineData(3, "mar")]
        [InlineData(4, "apr")]
        [InlineData(5, "mag")]
        [InlineData(6, "giu")]
        [InlineData(7, "lug")]
        [InlineData(8, "ago")]
        [InlineData(9, "set")]
        [InlineData(10, "ott")]
        [InlineData(11, "nov")]
        [InlineData(12, "dic")]
        public void AbbreviazioneMese_SegueIlMese(int mese, string atteso)
        {
            Assert.Equal(atteso, new DateOnly(2026, mese, 15).AbbreviazioneMese());
        }
    }
}
