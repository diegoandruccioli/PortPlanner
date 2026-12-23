using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Validazione;
using DipendentePersona = PortPlanner.Services.Shared.Dipendente;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Anagrafica
{
    public class ProfiloQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Oggi { get; set; }
        public required DateTimeOffset Istante { get; set; }
    }

    public class ProfiloPatenteDTO
    {
        public TipoPatente Tipo { get; set; }
        public StatoPatente Stato { get; set; }
        public DateOnly Scadenza { get; set; }
    }

    public class ProfiloDTO
    {
        public string NomeCompleto { get; set; } = string.Empty;
        public List<Ruolo> Ruoli { get; set; } = new();
        public TipoContratto TipoContratto { get; set; }
        public int? OreSettimanali { get; set; }
        public string TeamNome { get; set; } = string.Empty;
        public string CapogruppoNome { get; set; } = string.Empty;
        public List<ProfiloPatenteDTO> Patenti { get; set; } = new();
        public string Telefono { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public List<Slot> Preferenze { get; set; } = new();
        public int? OreSettimana { get; set; }
        public int? StraordinariSettimana { get; set; }
        public int? LimiteStraordinari { get; set; }
        public int? StraordinariAnno { get; set; }
    }

    // Recupera i dati di profilo e il riepilogo delle ore del dipendente.
    public class ProfiloService
    {
        private readonly PortPlannerDbContext _dbContext;
        private readonly ValidazioneService _validazione;

        public ProfiloService(PortPlannerDbContext dbContext, ValidazioneService validazione)
        {
            _dbContext = dbContext;
            _validazione = validazione;
        }

        public async Task<ProfiloDTO> Query(ProfiloQuery qry)
        {
            DipendentePersona dipendente = await _dbContext.Dipendenti
                .AsNoTracking()
                .Include(d => d.Utente)
                .Include(d => d.Team)
                    .ThenInclude(t => t.Capogruppo)
                        .ThenInclude(c => c.Utente)
                .Include(d => d.Ruoli)
                .Include(d => d.Patenti)
                .SingleOrDefaultAsync(d => d.Id == qry.DipendenteId);
            if (dipendente == null)
                return null;

            var preferenze = await _dbContext.PreferenzeSlot
                .AsNoTracking()
                .Where(p => p.DipendenteId == qry.DipendenteId)
                .OrderBy(p => p.Slot)
                .Select(p => p.Slot)
                .ToListAsync();

            RiepilogoOreDTO riepilogo = null;
            if (dipendente.TipoContratto == TipoContratto.AContratto)
            {
                riepilogo = await _validazione.Query(new RiepilogoOreQuery
                {
                    DipendenteId = qry.DipendenteId,
                    Data = qry.Oggi,
                    Istante = qry.Istante
                });
            }

            return new ProfiloDTO
            {
                NomeCompleto = dipendente.Utente.NomeCompleto,
                Ruoli = new[] { dipendente.RuoloPrincipale }
                    .Concat(dipendente.Ruoli.Select(r => r.Ruolo))
                    .Distinct()
                    .ToList(),
                TipoContratto = dipendente.TipoContratto,
                OreSettimanali = dipendente.OreSettimanali,
                TeamNome = dipendente.Team?.Nome ?? string.Empty,
                CapogruppoNome = dipendente.Team?.Capogruppo?.Utente?.NomeCompleto ?? string.Empty,
                Patenti = dipendente.Patenti
                    .OrderBy(p => p.Tipo)
                    .Select(p => new ProfiloPatenteDTO
                    {
                        Tipo = p.Tipo,
                        Stato = p.StatoAl(qry.Oggi),
                        Scadenza = p.Scadenza
                    })
                    .ToList(),
                Telefono = dipendente.Telefono ?? string.Empty,
                Email = dipendente.Utente.Email,
                Preferenze = preferenze,
                OreSettimana = riepilogo?.OreSettimana,
                StraordinariSettimana = riepilogo?.StraordinariSettimana,
                LimiteStraordinari = riepilogo?.LimiteStraordinari,
                StraordinariAnno = riepilogo?.StraordinariAnno
            };
        }
    }
}
