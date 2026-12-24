using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Shared
{
    public class CheckLoginCredentialsQuery
    {
        public string Email { get; set; }
        public string Password { get; set; }
    }

    // I dati di adesso di chi è già collegato, per tenere aggiornato il cookie.
    public class AccountCollegatoQuery
    {
        public Guid UtenteId { get; set; }
    }

    // Chi ha fatto il login: i dati che finiscono nel cookie.
    public class UtenteAutenticatoDTO
    {
        public Guid Id { get; set; }
        public string Email { get; set; }
        public string Nome { get; set; }
        public string Cognome { get; set; }
        public string NomeCompleto { get; set; }
        public Profilo Profilo { get; set; }

        // Vuoti per il Supervisore, che non è un lavoratore.
        public Guid? DipendenteId { get; set; }

        // Vuoto per il Supervisore e per i lavoratori senza team.
        public Guid? TeamId { get; set; }

        // Il nome del team, per mostrarlo accanto al profilo.
        public string TeamNome { get; set; }
    }

    public partial class SharedService
    {
        // Lo stesso messaggio vale per email inesistente, password errata e account non valido:
        // così non si capisce quali email esistono.
        private const string MessaggioCredenziali = "Email o password errate";

        // Vuoto se l'account non esiste più o non può più usare l'app.
        public async Task<UtenteAutenticatoDTO> Query(AccountCollegatoQuery qry)
        {
            var utente = await _dbContext.Utenti.AsNoTracking()
                .Include(u => u.Dipendente)
                .FirstOrDefaultAsync(u => u.Id == qry.UtenteId);

            return utente == null ? null : await Autenticato(utente);
        }

        // Controlla email e password e calcola il profilo di chi entra.
        // Lancia LoginException se le credenziali non sono valide.
        public async Task<UtenteAutenticatoDTO> Query(CheckLoginCredentialsQuery qry)
        {
            var email = qry.Email?.Trim().Normalize().ToLowerInvariant();

            var utente = await _dbContext.Utenti
                .Include(u => u.Dipendente)
                .FirstOrDefaultAsync(u => u.Email.ToLower() == email);

            if (utente == null || utente.IsMatchWithPassword(qry.Password) == false)
                throw new LoginException(MessaggioCredenziali);

            return await Autenticato(utente) ?? throw new LoginException(MessaggioCredenziali);
        }

        // Profilo e team di un account. Vuoto se non è né supervisore né lavoratore: non ha niente da fare nell'app.
        private async Task<UtenteAutenticatoDTO> Autenticato(Utente utente)
        {
            var risultato = new UtenteAutenticatoDTO
            {
                Id = utente.Id,
                Email = utente.Email,
                Nome = utente.Nome,
                Cognome = utente.Cognome,
                NomeCompleto = utente.NomeCompleto,
            };

            if (utente.IsSupervisore)
            {
                risultato.Profilo = Profilo.Supervisore;
                return risultato;
            }

            if (utente.Dipendente == null)
                return null;

            var dipendente = utente.Dipendente;
            var isCapogruppo = await _dbContext.Team.AnyAsync(t => t.DataArchiviazione == null && t.CapogruppoId == dipendente.Id);

            risultato.Profilo = isCapogruppo ? Profilo.Capogruppo : Profilo.Dipendente;
            risultato.DipendenteId = dipendente.Id;
            risultato.TeamId = dipendente.TeamId;
            risultato.TeamNome = await _dbContext.Team
                .Where(t => t.Id == dipendente.TeamId && t.DataArchiviazione == null)
                .Select(t => t.Nome)
                .FirstOrDefaultAsync();
            return risultato;
        }
    }

    // Il profilo non è un campo del database: si calcola al login, finisce nel cookie e si ricontrolla a ogni richiesta.
    // Decide la home e le pagine a cui si può accedere.
    public enum Profilo
    {
        // Utente con IsSupervisore. Non è un lavoratore: niente turni, niente team.
        Supervisore = 0,

        // Lavoratore che è il capogruppo di un team (Team.CapogruppoId). È un incarico, non un ruolo.
        Capogruppo = 1,

        // Tutti gli altri lavoratori, con o senza team.
        Dipendente = 2
    }
}
