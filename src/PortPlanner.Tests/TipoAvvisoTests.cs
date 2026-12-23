using PortPlanner.Domain;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Tests
{
    public class TipoAvvisoTests
    {
        [Theory]
        [InlineData(TipoAvviso.OreSettimanali, "Ore settimanali")]
        [InlineData(TipoAvviso.RiposoGiornaliero, "Riposo giornaliero")]
        [InlineData(TipoAvviso.TurniConsecutivi, "Turni consecutivi")]
        [InlineData(TipoAvviso.RiposoSettimanale, "Riposo settimanale")]
        [InlineData(TipoAvviso.StraordinariAnnui, "Straordinari annui")]
        [InlineData(TipoAvviso.LavoroNotturno, "Lavoro notturno")]
        [InlineData(TipoAvviso.UnTurnoAlGiorno, "Un turno al giorno")]
        [InlineData(TipoAvviso.DisponibilitaNonDichiarata, "Disponibilità rispettata")]
        public void Mostra_l_etichetta_italiana(TipoAvviso tipo, string etichetta) =>
            Assert.Equal(etichetta, tipo.Etichetta());
    }
}
