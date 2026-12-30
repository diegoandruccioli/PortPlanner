namespace PortPlanner.Services.Pianificazione
{
    // Siti, barche e turni: quello che serve alle schermate di pianificazione.
    public partial class PianificazioneService
    {
        PortPlannerDbContext _dbContext;

        public PianificazioneService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }
    }
}
