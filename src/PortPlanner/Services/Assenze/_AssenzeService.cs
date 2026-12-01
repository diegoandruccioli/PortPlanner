using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Services.Assenze
{
    public class RichiediAssenzaCommand
    {
        public Guid DipendenteId { get; set; }
        public TipoAssenza Tipo { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
        public string Motivo { get; set; }
        public Guid RichiedenteId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class ApprovaAssenzaCommand
    {
        public Guid AssenzaId { get; set; }
        public Guid DecisoreId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class RifiutaAssenzaCommand
    {
        public Guid AssenzaId { get; set; }
        public Guid DecisoreId { get; set; }
        public string MotivoRifiuto { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class RegistraMalattiaCommand
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
        public string Motivo { get; set; }
        public Guid DecisoreId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class AssenzaDTO
    {
        public Guid Id { get; set; }
        public Guid DipendenteId { get; set; }
        public TipoAssenza Tipo { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
        public string Motivo { get; set; }
        public StatoAssenza Stato { get; set; }
        public string MotivoRifiuto { get; set; }
        public Guid? DecisoreId { get; set; }
        public DateTimeOffset? DecisaIl { get; set; }
    }

    public class TurnoCoinvoltoAssenzaDTO
    {
        public Guid AssegnazionePersonaId { get; set; }
        public Guid BarcaId { get; set; }
        public string BarcaNome { get; set; }
        public Guid TeamId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Ruolo Ruolo { get; set; }
    }

    public class ApprovaAssenzaDTO
    {
        public AssenzaDTO Assenza { get; set; }
        public List<TurnoCoinvoltoAssenzaDTO> TurniScoperti { get; set; } = new();
    }

    public partial class AssenzeService
    {
        private readonly PortPlannerDbContext _dbContext;

        public AssenzeService(PortPlannerDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<AssenzaDTO> Handle(RichiediAssenzaCommand cmd)
        {
            VerificaPeriodo(cmd.Dal, cmd.Al);

            if (cmd.Tipo == TipoAssenza.Malattia)
                throw new InvalidOperationException("La malattia va registrata dal supervisore.");
            if (Enum.IsDefined(cmd.Tipo) == false)
                throw new InvalidOperationException("Il tipo di assenza non è valido.");

            var richiedente = await _dbContext.Utenti
                .Include(u => u.Dipendente)
                .SingleAsync(u => u.Id == cmd.RichiedenteId);
            if (richiedente.IsSupervisore || richiedente.Dipendente?.Id != cmd.DipendenteId)
                throw new InvalidOperationException("Solo il dipendente interessato può richiedere un'assenza.");

            await VerificaSovrapposizione(cmd.DipendenteId, cmd.Dal, cmd.Al);

            var assenza = new Assenza
            {
                DipendenteId = cmd.DipendenteId,
                Tipo = cmd.Tipo,
                Dal = cmd.Dal,
                Al = cmd.Al,
                Motivo = cmd.Motivo,
                Stato = StatoAssenza.InAttesa
            };

            _dbContext.Assenze.Add(assenza);
            await _dbContext.SaveChangesAsync();
            return InDTO(assenza);
        }

        public async Task<ApprovaAssenzaDTO> Handle(ApprovaAssenzaCommand cmd)
        {
            var decisore = await VerificaSupervisore(cmd.DecisoreId);
            var assenza = await _dbContext.Assenze.SingleAsync(a => a.Id == cmd.AssenzaId);
            VerificaStatoInAttesa(assenza);

            var turni = await TurniDellaPersona(assenza.DipendenteId, assenza.Dal, assenza.Al)
                .ToListAsync();
            var turniScoperti = turni
                .Where(t => RichiesteTempo.InizioSlot(t.AssegnazioneTeam.Data, t.AssegnazioneTeam.Slot) > cmd.Istante)
                .Select(t => InTurnoDTO(t))
                .ToList();

            Decidi(assenza, StatoAssenza.Approvata, decisore, cmd.Istante);
            await _dbContext.SaveChangesAsync();

            return new ApprovaAssenzaDTO
            {
                Assenza = InDTO(assenza),
                TurniScoperti = turniScoperti
            };
        }

        public async Task<AssenzaDTO> Handle(RifiutaAssenzaCommand cmd)
        {
            var decisore = await VerificaSupervisore(cmd.DecisoreId);
            var assenza = await _dbContext.Assenze.SingleAsync(a => a.Id == cmd.AssenzaId);
            VerificaStatoInAttesa(assenza);

            Decidi(assenza, StatoAssenza.Rifiutata, decisore, cmd.Istante);
            assenza.MotivoRifiuto = cmd.MotivoRifiuto;
            await _dbContext.SaveChangesAsync();
            return InDTO(assenza);
        }

        public async Task<AssenzaDTO> Handle(RegistraMalattiaCommand cmd)
        {
            VerificaPeriodo(cmd.Dal, cmd.Al);
            var decisore = await VerificaSupervisore(cmd.DecisoreId);
            var dipendenteEsistente = await _dbContext.Dipendenti.AnyAsync(d => d.Id == cmd.DipendenteId);
            if (dipendenteEsistente == false)
                throw new InvalidOperationException("Il dipendente dell'assenza non esiste.");

            var assenza = new Assenza
            {
                DipendenteId = cmd.DipendenteId,
                Tipo = TipoAssenza.Malattia,
                Dal = cmd.Dal,
                Al = cmd.Al,
                Motivo = cmd.Motivo
            };
            Decidi(assenza, StatoAssenza.Approvata, decisore, cmd.Istante);

            _dbContext.Assenze.Add(assenza);
            await _dbContext.SaveChangesAsync();
            return InDTO(assenza);
        }

        private IQueryable<AssegnazionePersona> TurniDellaPersona(Guid dipendenteId, DateOnly dal, DateOnly al) =>
            _dbContext.AssegnazioniPersone
                .AsNoTracking()
                .Include(p => p.AssegnazioneTeam).ThenInclude(a => a.Barca)
                .Where(p => p.DipendenteId == dipendenteId
                    && p.NonSvolto == false
                    && p.AssegnazioneTeam.Data >= dal
                    && p.AssegnazioneTeam.Data <= al);

        private async Task<Utente> VerificaSupervisore(Guid decisoreId)
        {
            var decisore = await _dbContext.Utenti.SingleAsync(u => u.Id == decisoreId);
            if (decisore.IsSupervisore == false)
                throw new InvalidOperationException("Solo il supervisore può decidere o registrare un'assenza.");

            return decisore;
        }

        private async Task VerificaSovrapposizione(Guid dipendenteId, DateOnly dal, DateOnly al)
        {
            var sovrapposta = await _dbContext.Assenze.AnyAsync(a =>
                a.DipendenteId == dipendenteId
                && a.Stato != StatoAssenza.Rifiutata
                && a.Dal <= al
                && a.Al >= dal);
            if (sovrapposta)
                throw new InvalidOperationException("Il periodo si sovrappone a un'altra assenza in attesa o approvata.");
        }

        private static void VerificaPeriodo(DateOnly dal, DateOnly al)
        {
            if (al < dal)
                throw new InvalidOperationException("La data finale dell'assenza non può precedere quella iniziale.");
        }

        private static void VerificaStatoInAttesa(Assenza assenza)
        {
            if (assenza.Stato != StatoAssenza.InAttesa)
                throw new InvalidOperationException("L'assenza deve essere in attesa per questa operazione.");
        }

        private static void Decidi(Assenza assenza, StatoAssenza stato, Utente decisore, DateTimeOffset istante)
        {
            assenza.Stato = stato;
            assenza.Decisore = decisore;
            assenza.DecisoreId = decisore.Id;
            assenza.DecisaIl = istante;
        }

        private static AssenzaDTO InDTO(Assenza assenza) =>
            new()
            {
                Id = assenza.Id,
                DipendenteId = assenza.DipendenteId,
                Tipo = assenza.Tipo,
                Dal = assenza.Dal,
                Al = assenza.Al,
                Motivo = assenza.Motivo,
                Stato = assenza.Stato,
                MotivoRifiuto = assenza.MotivoRifiuto,
                DecisoreId = assenza.DecisoreId,
                DecisaIl = assenza.DecisaIl
            };

        private static TurnoCoinvoltoAssenzaDTO InTurnoDTO(AssegnazionePersona persona) =>
            new()
            {
                AssegnazionePersonaId = persona.Id,
                BarcaId = persona.AssegnazioneTeam.BarcaId,
                BarcaNome = persona.AssegnazioneTeam.Barca.Nome,
                TeamId = persona.AssegnazioneTeam.TeamId,
                Data = persona.AssegnazioneTeam.Data,
                Slot = persona.AssegnazioneTeam.Slot,
                Ruolo = persona.Ruolo
            };
    }
}
