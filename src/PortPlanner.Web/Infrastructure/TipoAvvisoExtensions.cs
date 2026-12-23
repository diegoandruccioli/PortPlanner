using PortPlanner.Domain;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Web.Infrastructure
{
    public static class TipoAvvisoExtensions
    {
        public static string Etichetta(this TipoAvviso tipo) => tipo switch
        {
            TipoAvviso.OreSettimanali => "Ore settimanali",
            TipoAvviso.RiposoGiornaliero => "Riposo giornaliero",
            TipoAvviso.TurniConsecutivi => "Turni consecutivi",
            TipoAvviso.RiposoSettimanale => "Riposo settimanale",
            TipoAvviso.StraordinariAnnui => "Straordinari annui",
            TipoAvviso.LavoroNotturno => "Lavoro notturno",
            TipoAvviso.UnTurnoAlGiorno => "Un turno al giorno",
            TipoAvviso.DisponibilitaNonDichiarata => "Disponibilità rispettata",
            _ => "Vincolo contrattuale"
        };
    }
}
