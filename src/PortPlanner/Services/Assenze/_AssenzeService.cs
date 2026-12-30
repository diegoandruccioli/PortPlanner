using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Infrastructure;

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

    // Comando per annullare in modo monouso una decisione su un'assenza.
    public class AnnullaDecisioneAssenzaCommand
    {
        public Guid AssenzaId { get; set; }
        public Guid DecisoreId { get; set; }
        public StatoAssenza StatoPrima { get; set; }
        public StatoAssenza StatoDopo { get; set; }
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

        // Crea una richiesta di ferie o permesso in attesa, verificando identità, periodo e sovrapposizioni.
        public async Task<AssenzaDTO> Handle(RichiediAssenzaCommand cmd)
        {
            VerificaPeriodo(cmd.Dal, cmd.Al);

            if (cmd.Tipo == TipoAssenza.Malattia)
                throw new OperazioneNonConsentitaException("La malattia va registrata dal supervisore.");
            if (Enum.IsDefined(cmd.Tipo) == false)
                throw new OperazioneNonConsentitaException("Il tipo di assenza non è valido.");

            var richiedente = await _dbContext.Utenti
                .Include(u => u.Dipendente)
                .SingleOrDefaultAsync(u => u.Id == cmd.RichiedenteId)
                ?? throw new OperazioneNonConsentitaException("Il richiedente non esiste più.");
            if (richiedente.IsSupervisore || richiedente.Dipendente?.Id != cmd.DipendenteId)
                throw new OperazioneNonConsentitaException("Solo il dipendente interessato può richiedere un'assenza.");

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

        // Approva una richiesta pendente e restituisce i turni futuri che diventano scoperti senza modificarli.
        public async Task<ApprovaAssenzaDTO> Handle(ApprovaAssenzaCommand cmd)
        {
            var decisore = await VerificaSupervisore(cmd.DecisoreId);
            var assenza = await _dbContext.Assenze.SingleOrDefaultAsync(a => a.Id == cmd.AssenzaId)
                ?? throw new OperazioneNonConsentitaException("L'assenza non esiste più.");
            VerificaStatoInAttesa(assenza);

            var turni = await TurniDellaPersona(assenza.DipendenteId, assenza.Dal, assenza.Al)
                .ToListAsync();
            // Sono scoperti solo i turni il cui inizio è strettamente successivo all'istante della decisione.
            var turniScoperti = turni
                .Where(t => RichiesteTempo.InizioSlot(t.AssegnazioneTeam.Data, t.AssegnazioneTeam.Slot) > cmd.Istante)
                .Select(t => InTurnoDTO(t))
                .ToList();

            Decidi(assenza, StatoAssenza.Approvata, decisore, cmd.Istante);
            var ferie = assenza.Tipo == TipoAssenza.Ferie;
            AggiungiNotifica(
                assenza.DipendenteId,
                ferie ? TipoNotifica.FerieApprovate : TipoNotifica.PermessoApprovato,
                ferie ? "Ferie approvate" : "Permesso approvato",
                FormattaPeriodo(assenza.Dal, assenza.Al),
                cmd.Istante);
            await _dbContext.SaveChangesAsync();

            return new ApprovaAssenzaDTO
            {
                Assenza = InDTO(assenza),
                TurniScoperti = turniScoperti
            };
        }

        // Rifiuta una richiesta pendente, conservando il supervisore e l'eventuale motivo del rifiuto.
        public async Task<AssenzaDTO> Handle(RifiutaAssenzaCommand cmd)
        {
            var decisore = await VerificaSupervisore(cmd.DecisoreId);
            var assenza = await _dbContext.Assenze.SingleOrDefaultAsync(a => a.Id == cmd.AssenzaId)
                ?? throw new OperazioneNonConsentitaException("L'assenza non esiste più.");
            VerificaStatoInAttesa(assenza);

            Decidi(assenza, StatoAssenza.Rifiutata, decisore, cmd.Istante);
            assenza.MotivoRifiuto = cmd.MotivoRifiuto;
            var periodo = FormattaPeriodo(assenza.Dal, assenza.Al);
            var dettaglio = string.IsNullOrWhiteSpace(cmd.MotivoRifiuto)
                ? periodo
                : $"{periodo} · {cmd.MotivoRifiuto.Trim()}";
            var ferie = assenza.Tipo == TipoAssenza.Ferie;
            AggiungiNotifica(
                assenza.DipendenteId,
                ferie ? TipoNotifica.FerieRifiutate : TipoNotifica.PermessoRifiutato,
                ferie ? "Ferie rifiutate" : "Permesso rifiutato",
                dettaglio,
                cmd.Istante);
            await _dbContext.SaveChangesAsync();
            return InDTO(assenza);
        }

        // Annulla una decisione precedente sull'assenza se lo stato attuale corrisponde allo snapshot atteso.
        public async Task<AssenzaDTO> Handle(AnnullaDecisioneAssenzaCommand cmd)
        {
            var decisore = await VerificaSupervisore(cmd.DecisoreId);
            var assenza = await _dbContext.Assenze.SingleOrDefaultAsync(a => a.Id == cmd.AssenzaId)
                ?? throw new OperazioneNonConsentitaException("L'assenza non esiste più.");
            if (assenza.DecisoreId != decisore.Id)
                throw new OperazioneNonConsentitaException("Solo il supervisore che ha deciso può annullare la decisione.");
            if (assenza.Stato != cmd.StatoDopo)
                throw new OperazioneNonConsentitaException("Lo stato dell'assenza è già cambiato e non può essere annullato.");

            var tipoOriginale = TipoNotificaOriginale(assenza);
            var originale = tipoOriginale.HasValue
                ? await _dbContext.Notifiche.FirstOrDefaultAsync(n =>
                    n.DipendenteId == assenza.DipendenteId
                    && n.Tipo == tipoOriginale.Value
                    && n.Data == assenza.DecisaIl)
                : null;
            if (originale != null)
            {
                if (originale.Letto == false)
                {
                    _dbContext.Notifiche.Remove(originale);
                }
                else
                {
                    var dettaglio = $"La richiesta di {NomeTipoAssenza(assenza.Tipo)} " +
                        $"{FormattaPeriodo(assenza.Dal, assenza.Al)} è tornata in attesa.";
                    AggiungiNotifica(
                        assenza.DipendenteId,
                        TipoNotifica.DecisioneAnnullata,
                        "Decisione annullata",
                        dettaglio,
                        cmd.Istante);
                }
            }

            assenza.Stato = cmd.StatoPrima;
            assenza.DecisoreId = null;
            assenza.DecisaIl = null;
            assenza.MotivoRifiuto = null;
            await _dbContext.SaveChangesAsync();
            return InDTO(assenza);
        }

        // Registra la malattia come approvata dal supervisore; può sovrapporsi ad altre assenze perché è un fatto.
        public async Task<AssenzaDTO> Handle(RegistraMalattiaCommand cmd)
        {
            VerificaPeriodo(cmd.Dal, cmd.Al);
            var decisore = await VerificaSupervisore(cmd.DecisoreId);
            var dipendenteEsistente = await _dbContext.Dipendenti.AnyAsync(d => d.Id == cmd.DipendenteId);
            if (dipendenteEsistente == false)
                throw new OperazioneNonConsentitaException("Il dipendente dell'assenza non esiste.");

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
            AggiungiNotifica(
                cmd.DipendenteId,
                TipoNotifica.MalattiaRegistrata,
                "Malattia registrata",
                FormattaPeriodo(cmd.Dal, cmd.Al),
                cmd.Istante);
            await _dbContext.SaveChangesAsync();
            return InDTO(assenza);
        }

        // Aggiunge al contesto (senza salvare) la notifica di assenza per il dipendente, con il dettaglio limitato a 500 caratteri.
        private void AggiungiNotifica(Guid dipendenteId, TipoNotifica tipo, string titolo, string dettaglio, DateTimeOffset istante)
        {
            if (dettaglio.Length > 500)
                dettaglio = dettaglio[..500];
            _dbContext.Notifiche.Add(NotificheService.Prepara(new CreaNotificaCommand
            {
                DipendenteId = dipendenteId,
                Tipo = tipo,
                Titolo = titolo,
                Dettaglio = dettaglio,
                Link = "/Dipendente/Turni",
                Data = istante
            }));
        }

        // Seleziona i turni del periodo non marcati NonSvolto; il periodo include entrambe le date estreme.
        private IQueryable<AssegnazionePersona> TurniDellaPersona(Guid dipendenteId, DateOnly dal, DateOnly al) =>
            _dbContext.AssegnazioniPersone
                .AsNoTracking()
                .Include(p => p.AssegnazioneTeam).ThenInclude(a => a.Barca)
                .Where(p => p.DipendenteId == dipendenteId
                    && p.NonSvolto == false
                    && p.AssegnazioneTeam.Data >= dal
                    && p.AssegnazioneTeam.Data <= al);

        // Limita le decisioni e la registrazione della malattia agli utenti supervisore.
        private async Task<Utente> VerificaSupervisore(Guid decisoreId)
        {
            var decisore = await _dbContext.Utenti.SingleOrDefaultAsync(u => u.Id == decisoreId)
                ?? throw new OperazioneNonConsentitaException("Il decisore non esiste più.");
            if (decisore.IsSupervisore == false)
                throw new OperazioneNonConsentitaException("Solo il supervisore può decidere o registrare un'assenza.");

            return decisore;
        }

        // Ferie e permessi non possono sovrapporsi a un'altra assenza in attesa o approvata.
        private async Task VerificaSovrapposizione(Guid dipendenteId, DateOnly dal, DateOnly al)
        {
            var sovrapposta = await _dbContext.Assenze.AnyAsync(a =>
                a.DipendenteId == dipendenteId
                && a.Stato != StatoAssenza.Rifiutata
                && a.Dal <= al
                && a.Al >= dal);
            if (sovrapposta)
                throw new OperazioneNonConsentitaException("Il periodo si sovrappone a un'altra assenza in attesa o approvata.");
        }

        // Impedisce periodi vuoti o invertiti: Al deve essere uguale o successiva a Dal.
        internal static void VerificaPeriodo(DateOnly dal, DateOnly al)
        {
            if (al < dal)
                throw new OperazioneNonConsentitaException("La data finale dell'assenza non può precedere quella iniziale.");
        }

        private static string FormattaPeriodo(DateOnly dal, DateOnly al) =>
            dal == al ? $"{dal:dd/MM/yyyy}" : $"{dal:dd/MM/yyyy} – {al:dd/MM/yyyy}";

        private static TipoNotifica? TipoNotificaOriginale(Assenza assenza) =>
            (assenza.Stato, assenza.Tipo) switch
            {
                (StatoAssenza.Approvata, TipoAssenza.Ferie) => TipoNotifica.FerieApprovate,
                (StatoAssenza.Approvata, TipoAssenza.Permesso) => TipoNotifica.PermessoApprovato,
                (StatoAssenza.Rifiutata, TipoAssenza.Ferie) => TipoNotifica.FerieRifiutate,
                (StatoAssenza.Rifiutata, TipoAssenza.Permesso) => TipoNotifica.PermessoRifiutato,
                _ => null
            };

        private static string NomeTipoAssenza(TipoAssenza tipo) =>
            tipo == TipoAssenza.Ferie ? "ferie" : "permesso";

        // Solo una richiesta non ancora decisa può essere approvata o rifiutata.
        private static void VerificaStatoInAttesa(Assenza assenza)
        {
            if (assenza.Stato != StatoAssenza.InAttesa)
                throw new OperazioneNonConsentitaException("L'assenza deve essere in attesa per questa operazione.");
        }

        // Conserva stato, supervisore e istante della decisione in un unico passaggio.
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
