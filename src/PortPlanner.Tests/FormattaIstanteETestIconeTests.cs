using System.Globalization;
using PortPlanner.Domain;
using PortPlanner.Web.Infrastructure;
using AvvisiVm = PortPlanner.Web.Areas.Capogruppo.Avvisi.IndexViewModel;
using NotificheVm = PortPlanner.Web.Areas.Dipendente.Notifiche.IndexViewModel;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Avvisi;

namespace PortPlanner.Tests
{
    // Il testo dell'istante nelle liste di avvisi e notifiche, e le icone per tipo.
    public class FormattaIstanteETestIconeTests
    {
        private const string IconaDiRiserva = "fa-regular fa-bell";

        // Gli istanti partono dalla data locale della macchina, così il test non dipende dal fuso.
        private static DateTimeOffset Locale(DateTime giorno, int ore, int minuti)
        {
            var locale = DateTime.SpecifyKind(giorno.Date.AddHours(ore).AddMinutes(minuti), DateTimeKind.Local);

            return new DateTimeOffset(locale);
        }

        private static DateOnly Oggi() => Orologio.Oggi;

        private static DateTime DataDiOggi() => Oggi().ToDateTime(TimeOnly.MinValue);

        public static IEnumerable<object[]> Formattatori()
        {
            yield return new object[] { (Func<DateOnly, DateTimeOffset, string>)((oggi, i) => new AvvisiVm { Oggi = oggi }.FormattaIstante(i)) };
            yield return new object[] { (Func<DateOnly, DateTimeOffset, string>)((oggi, i) => new NotificheVm { Oggi = oggi }.FormattaIstante(i)) };
        }

        [Theory]
        [MemberData(nameof(Formattatori))]
        public void FormattaIstante_DiOggi_DiceOggiConOra(Func<DateOnly, DateTimeOffset, string> formatta)
        {
            Assert.Equal("Oggi 09:05", formatta(Oggi(), Locale(DataDiOggi(), 9, 5)));
        }

        [Theory]
        [MemberData(nameof(Formattatori))]
        public void FormattaIstante_DiIeri_DiceIeriConOra(Func<DateOnly, DateTimeOffset, string> formatta)
        {
            Assert.Equal("Ieri 23:40", formatta(Oggi(), Locale(DataDiOggi().AddDays(-1), 23, 40)));
        }

        [Theory]
        [MemberData(nameof(Formattatori))]
        public void FormattaIstante_DiUnAltroGiorno_UsaGiornoMeseEOraInItaliano(Func<DateOnly, DateTimeOffset, string> formatta)
        {
            var giorno = DataDiOggi().AddDays(-5);
            var atteso = giorno.Date.AddHours(14).AddMinutes(30).ToString("ddd d MMM HH:mm", CultureInfo.GetCultureInfo("it-IT"));

            Assert.Equal(atteso, formatta(Oggi(), Locale(giorno, 14, 30)));
        }

        [Theory]
        [MemberData(nameof(Formattatori))]
        public void FormattaIstante_DiDomani_NonDiceOggiNeIeri(Func<DateOnly, DateTimeOffset, string> formatta)
        {
            var testo = formatta(Oggi(), Locale(DataDiOggi().AddDays(1), 8, 0));

            Assert.DoesNotContain("Oggi", testo);
            Assert.DoesNotContain("Ieri", testo);
        }

        [Fact]
        public void IconaPerTipo_DiOgniTipoNotifica_ENonVuota()
        {
            foreach (var tipo in Enum.GetValues<TipoNotifica>())
                Assert.False(string.IsNullOrWhiteSpace(NotificheVm.IconaPerTipo(tipo)), tipo.ToString());
        }

        [Fact]
        public void IconaPerTipo_NotificheConIconaDiRiserva_SonoQuelleNote()
        {
            var inRiserva = Enum.GetValues<TipoNotifica>()
                .Where(t => NotificheVm.IconaPerTipo(t) == IconaDiRiserva)
                .Select(t => t.ToString())
                .OrderBy(n => n)
                .ToList();

            Assert.Equal(new List<string>(), inRiserva);
        }

        [Fact]
        public void IconaPerTipo_DiOgniTipoAvviso_ENonVuota()
        {
            foreach (var tipo in Enum.GetValues<TipoAvvisoInformativo>())
                Assert.False(string.IsNullOrWhiteSpace(AvvisiVm.IconaPerTipo(tipo)), tipo.ToString());
        }

        [Fact]
        public void IconaPerTipo_AvvisiConIconaDiRiserva_SonoQuelliNoti()
        {
            // Fallback noto: questi due tipi non hanno un'icona propria e mostrano la campanella.
            var inRiserva = Enum.GetValues<TipoAvvisoInformativo>()
                .Where(t => AvvisiVm.IconaPerTipo(t) == IconaDiRiserva)
                .Select(t => t.ToString())
                .OrderBy(n => n)
                .ToList();

            Assert.Equal(new List<string> { "TeamGestoreAssegnato", "TeamGestoreRimosso" }, inRiserva);
        }
    }
}
