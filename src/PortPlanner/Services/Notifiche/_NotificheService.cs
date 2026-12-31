namespace PortPlanner.Services.Notifiche
{
    // Gestisce le notifiche personali dei dipendenti.
    public partial class NotificheService
    {
        private readonly PortPlannerDbContext _dbContext;

        public NotificheService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }
    }
}
