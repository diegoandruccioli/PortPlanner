using PortPlanner.Services.GestioneTeam;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // "Il mio team": la scheda di consultazione del team del capogruppo.
    public class TeamCapogruppoIndexViewModel
    {
        // Vuoto se il capogruppo non ha un team.
        public TeamCapogruppoDTO Team { get; set; }

        public void SetTeam(TeamCapogruppoDTO team) => Team = team;
    }
}
