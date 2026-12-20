using PortPlanner.Services;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Tests
{
    // Il solo posto che sa con quali dipendenze si costruisce ogni servizio.
    internal static class ServiziDiTest
    {
        public static AnagraficaService Anagrafica(PortPlannerDbContext db) =>
            new(db, new ValidazioneService(db));

        public static AssenzeService Assenze(PortPlannerDbContext db) => new(db);

        public static AvvisiService Avvisi(PortPlannerDbContext db) => new(db);

        public static DisponibilitaService Disponibilita(PortPlannerDbContext db) =>
            new(db, new AssenzeService(db));

        public static NotificheService Notifiche(PortPlannerDbContext db) => new(db);

        public static PianificazioneService Pianificazione(PortPlannerDbContext db) =>
            new(db, new ValidazioneService(db), new RichiesteService(db),
                new AssenzeService(db), new AvvisiService(db));

        public static ProfiloService Profilo(PortPlannerDbContext db) =>
            new(db, new ValidazioneService(db));

        public static RichiesteService Richieste(PortPlannerDbContext db) => new(db);

        public static SharedService Shared(PortPlannerDbContext db) => new(db);

        public static TeamService Team(PortPlannerDbContext db) => new(db);

        public static TurniService Turni(PortPlannerDbContext db) => new(db);

        public static ValidazioneService Validazione(PortPlannerDbContext db) => new(db);
    }
}
