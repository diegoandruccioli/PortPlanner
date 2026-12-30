using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Anagrafica
{
    public class SalvaLavoratoreCommand
    {
        public Guid? DipendenteId { get; set; }
        public DatiLavoratore Dati { get; set; }
        public DateOnly Oggi { get; set; }
    }

    public class SalvaLavoratoreDTO
    {
        public Guid? Id { get; set; }
        public DatiLavoratore Precedenti { get; set; }
        public string Versione { get; set; }
        public string NomeCompleto { get; set; }
    }

    public partial class AnagraficaService
    {
        public async Task<SalvaLavoratoreDTO> Handle(SalvaLavoratoreCommand cmd)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            var dati = cmd.Dati;
            var d = cmd.DipendenteId.HasValue ? await CaricaLavoratore(cmd.DipendenteId.Value, true) : null;
            if (cmd.DipendenteId.HasValue && d == null)
                return new SalvaLavoratoreDTO();

            var precedenti = d == null ? null : LeggiDati(d);
            if (precedenti != null && dati.Versione != precedenti.Versione)
                throw new OperazioneNonConsentitaException("I dati sono cambiati. Riapri la scheda prima di salvare.");

            var nome = dati.Nome?.Trim();
            var cognome = dati.Cognome?.Trim();
            var email = dati.Email?.Trim().Normalize().ToLowerInvariant();
            var contratto = d?.TipoContratto ?? dati.TipoContratto;
            if (string.IsNullOrEmpty(nome))
                throw new OperazioneNonConsentitaException("Il nome è obbligatorio.");
            if (string.IsNullOrEmpty(cognome))
                throw new OperazioneNonConsentitaException("Il cognome è obbligatorio.");
            if (string.IsNullOrEmpty(email) || email.Any(char.IsWhiteSpace) || !new EmailAddressAttribute().IsValid(email))
                throw new OperazioneNonConsentitaException("Inserisci un indirizzo email valido.");
            if ((await _dbContext.Utenti.AsNoTracking().Where(u => d == null || u.Id != d.UtenteId)
                .Select(u => u.Email).ToListAsync()).Any(e => string.Equals(e?.Trim().Normalize(), email, StringComparison.OrdinalIgnoreCase)))
                throw new OperazioneNonConsentitaException("L'indirizzo email è già in uso.");
            if (!contratto.HasValue || !Enum.IsDefined(contratto.Value))
                throw new OperazioneNonConsentitaException("Seleziona il tipo di contratto.");
            if (contratto == TipoContratto.AContratto && dati.OreSettimanali is not (36 or 38))
                throw new OperazioneNonConsentitaException("Seleziona 36 o 38 ore settimanali.");
            if (!dati.RuoloPrincipale.HasValue || !Enum.IsDefined(dati.RuoloPrincipale.Value))
                throw new OperazioneNonConsentitaException("Seleziona almeno un ruolo.");
            var aggiuntivi = dati.RuoliAggiuntivi ?? Array.Empty<Ruolo>();
            if (aggiuntivi.Any(r => !Enum.IsDefined(r)))
                throw new OperazioneNonConsentitaException("Seleziona ruoli validi.");
            if (d == null && DisponibilitaService.ErrorePreferenze(dati.Preferenze) is string errorePreferenze)
                throw new OperazioneNonConsentitaException(errorePreferenze);

            if (d == null)
            {
                d = new Dipendente { Utente = new Utente { PasswordHash = Utente.CalcolaHash(DataGenerator.PasswordDiProva) } };
                _dbContext.Dipendenti.Add(d);
                _dbContext.PreferenzeSlot.AddRange(DisponibilitaService.NuovePreferenze(d.Id, dati.Preferenze));
            }

            d.Utente.Nome = nome;
            d.Utente.Cognome = cognome;
            d.Utente.Email = email;
            d.Telefono = string.IsNullOrWhiteSpace(dati.Telefono) ? null : dati.Telefono.Trim();
            d.TipoContratto = contratto.Value;
            d.OreSettimanali = contratto == TipoContratto.AContratto ? dati.OreSettimanali : null;
            d.DataInizioContratto = dati.DataAssunzione ?? precedenti?.DataAssunzione ?? cmd.Oggi;
            d.RuoloPrincipale = dati.RuoloPrincipale.Value;
            var ruoli = aggiuntivi.Where(r => r != Ruolo.Operaio && r != d.RuoloPrincipale).ToHashSet();
            foreach (var ruolo in d.Ruoli.ToArray())
                if (!ruoli.Remove(ruolo.Ruolo))
                    _dbContext.Remove(ruolo);
            foreach (var ruolo in ruoli)
                d.Ruoli.Add(new DipendenteRuolo { Ruolo = ruolo });

            AggiornaPatente(d, TipoPatente.Gru, dati.Gru);
            AggiornaPatente(d, TipoPatente.Muletto, dati.Muletto);
            await _dbContext.SaveChangesAsync();
            TeamMutationGate.Shared.RegistraAnagrafica(d.Id);
            var versione = LeggiDati(await CaricaLavoratore(d.Id, false)).Versione;
            if (precedenti != null)
                precedenti.Versione = versione;
            return new SalvaLavoratoreDTO
            {
                Id = d.Id,
                Precedenti = precedenti,
                Versione = precedenti == null ? VersioneCreazione(versione, dati.Preferenze) : versione,
                NomeCompleto = d.Utente.NomeCompleto
            };
        }

        private void AggiornaPatente(Dipendente d, TipoPatente tipo, DateOnly? scadenza)
        {
            var patente = d.Patenti.SingleOrDefault(p => p.Tipo == tipo);
            if (patente != null && !scadenza.HasValue)
                _dbContext.Remove(patente);
            else if (patente != null)
                patente.Scadenza = scadenza.Value;
            else if (scadenza.HasValue)
                d.Patenti.Add(new Patente { Tipo = tipo, Scadenza = scadenza.Value });
        }
    }
}
