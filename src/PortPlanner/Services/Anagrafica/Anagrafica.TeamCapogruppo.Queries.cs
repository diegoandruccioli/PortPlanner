using System;
using System.Linq;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Anagrafica
{
    public class PerimetroTeamCapogruppo
    {
        public Guid TeamId { get; set; }
        public Guid CapogruppoId { get; set; }
    }

    public partial class AnagraficaService
    {
        private IQueryable<Dipendente> DipendentiDelTeam(PerimetroTeamCapogruppo perimetro) =>
            _dbContext.Dipendenti.Where(d => d.TeamId == perimetro.TeamId && d.Team.DataArchiviazione == null
                && d.Team.CapogruppoId == perimetro.CapogruppoId && d.Team.Capogruppo.TeamId == perimetro.TeamId);
    }
}
