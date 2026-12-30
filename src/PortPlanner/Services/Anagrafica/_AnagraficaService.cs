using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Anagrafica
{
    public partial class AnagraficaService
    {
        private readonly PortPlannerDbContext _dbContext;

        public AnagraficaService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }
    }
}
