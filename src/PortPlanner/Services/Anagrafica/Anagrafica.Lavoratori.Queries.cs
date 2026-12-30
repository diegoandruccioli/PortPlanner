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

    public partial class AnagraficaService
    {
        public async Task<DatiLavoratore> Query(DatiLavoratoreQuery qry)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            var d = await CaricaLavoratore(qry.DipendenteId, false);
            return d == null ? null : LeggiDati(d);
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
    }
}
