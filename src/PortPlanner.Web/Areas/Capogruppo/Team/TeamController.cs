using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    public partial class TeamController : CapogruppoBaseController
    {
        private readonly TeamService _team;

        public TeamController(TeamService team)
        {
            _team = team;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index()
        {
            var model = new TeamCapogruppoIndexViewModel();
            if (Identita.TeamId is not { } teamId || Identita.DipendenteId is not { } capogruppoId)
                return View(model);

            var istante = Orologio.Adesso;
            model.SetTeam(await _team.Query(new TeamCapogruppoQuery
            {
                TeamId = teamId,
                CapogruppoId = capogruppoId,
                Oggi = Orologio.OggiAl(istante),
                Istante = istante
            }));
            return View(model);
        }
    }
}
