using System;
using System.Collections.Generic;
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
    public class DatiLavoratore
    {
        public string Nome { get; set; }
        public string Cognome { get; set; }
        public string Email { get; set; }
        public string Telefono { get; set; }
        public TipoContratto? TipoContratto { get; set; }
        public DateOnly? DataAssunzione { get; set; }
        public int? OreSettimanali { get; set; }
        public Ruolo? RuoloPrincipale { get; set; }
        public Ruolo[] RuoliAggiuntivi { get; set; } = Array.Empty<Ruolo>();
        public DateOnly? Gru { get; set; }
        public DateOnly? Muletto { get; set; }
        public string Versione { get; set; }
        public Slot[] Preferenze { get; set; } = Array.Empty<Slot>();
    }

    public class DatiLavoratoreQuery
    {
        public Guid DipendenteId { get; set; }
    }

    public class SalvaLavoratoreCommand
    {
        public Guid? DipendenteId { get; set; }
        public DatiLavoratore Dati { get; set; }
        public DateOnly Oggi { get; set; }
    }

    public class SalvaLavoratoreDTO
    {
        public Guid? Id { get; set; }
        public Dictionary<string, string> Errori { get; set; }
        public DatiLavoratore Precedenti { get; set; }
        public string Versione { get; set; }
        public string NomeCompleto { get; set; }
    }

    public partial class AnagraficaService
    {
        public async Task<DatiLavoratore> Query(DatiLavoratoreQuery qry)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            var d = await CaricaLavoratore(qry.DipendenteId, false);
            return d == null ? null : LeggiDati(d);
        }

        public async Task<SalvaLavoratoreDTO> Handle(SalvaLavoratoreCommand cmd)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            var errori = new Dictionary<string, string>();
            var dati = cmd.Dati;
            var d = cmd.DipendenteId.HasValue ? await CaricaLavoratore(cmd.DipendenteId.Value, true) : null;
            if (cmd.DipendenteId.HasValue && d == null)
                return new SalvaLavoratoreDTO { Errori = errori };

            var precedenti = d == null ? null : LeggiDati(d);
            if (precedenti != null && dati.Versione != precedenti.Versione)
                errori[""] = "I dati sono cambiati. Riapri la scheda prima di salvare.";

            var nome = dati.Nome?.Trim();
            var cognome = dati.Cognome?.Trim();
            var email = dati.Email?.Trim().Normalize().ToLowerInvariant();
            var contratto = d?.TipoContratto ?? dati.TipoContratto;
            if (string.IsNullOrEmpty(nome)) errori[nameof(dati.Nome)] = "Il nome è obbligatorio.";
            if (string.IsNullOrEmpty(cognome)) errori[nameof(dati.Cognome)] = "Il cognome è obbligatorio.";
            if (string.IsNullOrEmpty(email) || email.Any(char.IsWhiteSpace) || !new EmailAddressAttribute().IsValid(email))
                errori[nameof(dati.Email)] = "Inserisci un indirizzo email valido.";
            else if ((await _dbContext.Utenti.AsNoTracking().Where(u => d == null || u.Id != d.UtenteId)
                .Select(u => u.Email).ToListAsync()).Any(e => string.Equals(e?.Trim().Normalize(), email, StringComparison.OrdinalIgnoreCase)))
                errori[nameof(dati.Email)] = "L'indirizzo email è già in uso.";
            if (!contratto.HasValue || !Enum.IsDefined(contratto.Value))
                errori[nameof(dati.TipoContratto)] = "Seleziona il tipo di contratto.";
            if (contratto == TipoContratto.AContratto && dati.OreSettimanali is not (36 or 38))
                errori[nameof(dati.OreSettimanali)] = "Seleziona 36 o 38 ore settimanali.";
            if (!dati.RuoloPrincipale.HasValue || !Enum.IsDefined(dati.RuoloPrincipale.Value))
                errori[nameof(dati.RuoloPrincipale)] = "Seleziona almeno un ruolo.";
            var aggiuntivi = dati.RuoliAggiuntivi ?? Array.Empty<Ruolo>();
            if (aggiuntivi.Any(r => !Enum.IsDefined(r)))
                errori[nameof(dati.RuoliAggiuntivi)] = "Seleziona ruoli validi.";
            if (d == null && DisponibilitaService.ErrorePreferenze(dati.Preferenze) is string errorePreferenze)
                errori[nameof(dati.Preferenze)] = errorePreferenze;
            if (errori.Count != 0)
                return new SalvaLavoratoreDTO { Errori = errori };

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
                Errori = errori,
                Precedenti = precedenti,
                Versione = precedenti == null ? VersioneCreazione(versione, dati.Preferenze) : versione,
                NomeCompleto = d.Utente.NomeCompleto
            };
        }

        private Task<Dipendente> CaricaLavoratore(Guid id, bool tracciato)
        {
            var dipendenti = tracciato ? _dbContext.Dipendenti.AsTracking() : _dbContext.Dipendenti.AsNoTracking();
            return dipendenti.Include(d => d.Utente).Include(d => d.Ruoli).Include(d => d.Patenti)
                .FirstOrDefaultAsync(d => d.Id == id);
        }

        private DatiLavoratore LeggiDati(Dipendente d)
        {
            var dati = new DatiLavoratore
            {
                Nome = d.Utente.Nome, Cognome = d.Utente.Cognome, Email = d.Utente.Email, Telefono = d.Telefono,
                TipoContratto = d.TipoContratto, DataAssunzione = d.DataInizioContratto, OreSettimanali = d.OreSettimanali,
                RuoloPrincipale = d.RuoloPrincipale, RuoliAggiuntivi = d.Ruoli.Select(r => r.Ruolo).OrderBy(r => r).ToArray(),
                Gru = d.Patenti.SingleOrDefault(p => p.Tipo == TipoPatente.Gru)?.Scadenza,
                Muletto = d.Patenti.SingleOrDefault(p => p.Tipo == TipoPatente.Muletto)?.Scadenza
            };
            dati.Versione = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(new { Dati = dati, Versione = TeamMutationGate.Shared.VersioneAnagrafica(d.Id) }))));
            return dati;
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
