using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services
{
    // I DbSet sono riuniti qui. EF costruisce il modello con le convenzioni e le annotazioni delle entità.
    public partial class PortPlannerDbContext : DbContext
    {
        public PortPlannerDbContext()
        {
        }

        // Il costruttore non semina più il database: lo fa Startup all'avvio (DataGenerator.Initialize),
        // così i test partono da un database vuoto e quelli sul seed scelgono la data di "oggi".
        public PortPlannerDbContext(DbContextOptions<PortPlannerDbContext> options) : base(options)
        {
        }

        public DbSet<Utente> Utenti { get; set; }
        public DbSet<Dipendente> Dipendenti { get; set; }
        public DbSet<DipendenteRuolo> DipendentiRuoli { get; set; }
        public DbSet<Patente> Patenti { get; set; }
        public DbSet<Team> Team { get; set; }

        public DbSet<Assenza> Assenze { get; set; }
        public DbSet<Avviso> Avvisi { get; set; }
        public DbSet<Notifica> Notifiche { get; set; }

        public DbSet<DisponibilitaGiorno> DisponibilitaGiorni { get; set; }
        public DbSet<PreferenzaSlot> PreferenzeSlot { get; set; }

        public DbSet<Sito> Siti { get; set; }
        public DbSet<Barca> Barche { get; set; }
        public DbSet<GestioneBarca> GestioniBarche { get; set; }
        public DbSet<AssegnazioneTeam> AssegnazioniTeam { get; set; }
        public DbSet<SlotNonLavorativo> SlotNonLavorativi { get; set; }
        public DbSet<AssegnazionePersona> AssegnazioniPersone { get; set; }
        public DbSet<Richiesta> Richieste { get; set; }
    }
}
