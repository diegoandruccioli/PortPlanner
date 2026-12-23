using System;
using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Anagrafica
{
    public record PerimetroTeamCapogruppo(Guid TeamId, Guid CapogruppoId);

    public partial class AnagraficaService
    {
        private IQueryable<Dipendente> DipendentiDelTeam(PerimetroTeamCapogruppo perimetro) =>
            _dbContext.Dipendenti.Where(d => d.TeamId == perimetro.TeamId && d.Team.DataArchiviazione == null
                && d.Team.CapogruppoId == perimetro.CapogruppoId && d.Team.Capogruppo.TeamId == perimetro.TeamId);
    }
}
