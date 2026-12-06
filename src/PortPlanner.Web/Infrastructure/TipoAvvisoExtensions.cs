using PortPlanner.Domain;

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
            _ => "Vincolo contrattuale"
        };
    }
}
