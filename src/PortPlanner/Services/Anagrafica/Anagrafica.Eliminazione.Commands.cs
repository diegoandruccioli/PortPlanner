using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Anagrafica
{
    public class EliminaLavoratoreCommand
    {
        public Guid Id { get; set; }
        public Guid? SostitutoId { get; set; }
        public string Versione { get; set; }
        public DateTimeOffset Istante { get; set; }
        public bool AnnullaCreazione { get; set; }
    }

    public partial class AnagraficaService
    {
        public async Task<string> Handle(EliminaLavoratoreCommand cmd)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            var (anteprima, d, team, riferimenti, persone, richieste) = await LeggiEliminazione(cmd.Id, cmd.Istante);
            if (anteprima == null)
                return null;

            var assenze = await _dbContext.Assenze.Where(a => a.DipendenteId == d.Id || a.DecisoreId == d.UtenteId).ToListAsync();
            var disponibilita = await _dbContext.DisponibilitaGiorni.Where(g => g.DipendenteId == d.Id).ToListAsync();
            var preferenze = await _dbContext.PreferenzeSlot.Where(g => g.DipendenteId == d.Id).ToListAsync();
            if (cmd.AnnullaCreazione)
            {
                if (cmd.Versione != VersioneCreazione(LeggiDati(d).Versione, preferenze.Select(p => p.Slot)) || team != null || riferimenti.Count != 0 ||
                    persone.Count != 0 || richieste.Count != 0 || assenze.Count != 0 || disponibilita.Count != 0)
                    throw new OperazioneNonConsentitaException("Il lavoratore è già stato modificato o utilizzato.");
            }
            else if (cmd.Versione != anteprima.Versione)
                throw new OperazioneNonConsentitaException("Le conseguenze sono cambiate. Verifica di nuovo i dati prima di confermare.");

            var sostituto = anteprima.RichiedeSostituto
                ? team.Membri.SingleOrDefault(m => m.Id == cmd.SostitutoId && m.Id != d.Id && m.TipoContratto == TipoContratto.AContratto)
                : null;
            if (anteprima.RichiedeSostituto && sostituto == null)
                throw new OperazioneNonConsentitaException("Seleziona un altro membro del team a contratto come capogruppo.");

            var avvisi = await _dbContext.Avvisi.Where(a => a.CapogruppoId == d.Id).ToListAsync();
            var notifiche = await _dbContext.Notifiche.Where(a => a.DipendenteId == d.Id).ToListAsync();
            var slot = persone.Select(p => p.AssegnazioneTeam)
                .Select(a => new ChiaveSlot(a.BarcaId, a.Data, a.Slot)).ToArray();
            var lavorate = persone.Where(p => p.DipendenteId == d.Id).ToList();
            await Richiesta.ScollegaDaAssegnazioni(_dbContext, lavorate);
            foreach (var richiesta in richieste)
                Richiesta.ScollegaLavoratore(richiesta, d.Id, d.UtenteId);

            void RimuoviLavoratore()
            {
                foreach (var storico in riferimenti.Where(t => t.CapogruppoId == d.Id))
                {
                    storico.CapogruppoStorico = anteprima.Nome;
                    storico.CapogruppoId = null;
                    storico.Capogruppo = null;
                    storico.Versione = Guid.NewGuid();
                }
                foreach (var assenza in assenze)
                {
                    if (assenza.DipendenteId == d.Id)
                        _dbContext.Assenze.Remove(assenza);
                    else
                    {
                        assenza.DecisoreId = null;
                        assenza.Decisore = null;
                    }
                }
                _dbContext.AssegnazioniPersone.RemoveRange(lavorate);
                _dbContext.DisponibilitaGiorni.RemoveRange(disponibilita);
                _dbContext.PreferenzeSlot.RemoveRange(preferenze);
                _dbContext.Avvisi.RemoveRange(avvisi);
                _dbContext.Notifiche.RemoveRange(notifiche);
                _dbContext.Dipendenti.Remove(d);
                _dbContext.Utenti.Remove(d.Utente);
                TeamMutationGate.Shared.RegistraAppartenenza(d.Id);
            }

            if (anteprima.ArchiviaTeam)
            {
                await TeamService.ArchiviaTeam(_dbContext, team,
                    new EliminaTeamCommand { TeamId = team.Id, Istante = cmd.Istante }, null,
                    _ => RimuoviLavoratore(), slot, eliminaUltimoMembro: true);
            }
            else
            {
                if (team != null)
                    team.Versione = Guid.NewGuid();
                if (sostituto != null)
                {
                    team.CapogruppoId = sostituto.Id;
                    team.Capogruppo = sostituto;
                }
                RimuoviLavoratore();
                await TeamMutationGate.Shared.SalvaSlot(slot, () => _dbContext.SaveChangesAsync());
            }
            TeamMutationGate.Shared.DimenticaAnagrafica(d.Id);
            return anteprima.Nome;
        }

        private static string VersioneCreazione(string versione, IEnumerable<Slot> slot) =>
            $"{versione}:{string.Join(",", slot.OrderBy(s => s))}";
    }
}
