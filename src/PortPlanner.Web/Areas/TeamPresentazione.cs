using PortPlanner.Domain;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas
{
    public static class TeamPresentazione
    {
        public static string NomeRuolo(Ruolo ruolo) => ruolo switch
        {
            Ruolo.Gruista => "Gruisti",
            Ruolo.Muletista => "Mulettisti",
            _ => "Operai"
        };
    }
}
