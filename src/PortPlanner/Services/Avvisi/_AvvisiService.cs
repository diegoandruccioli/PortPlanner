namespace PortPlanner.Services.Avvisi
{
    // Gestisce gli avvisi del capogruppo.
    public partial class AvvisiService
    {
        private readonly PortPlannerDbContext _dbContext;

        public AvvisiService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }
    }
}
