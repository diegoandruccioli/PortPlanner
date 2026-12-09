using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Avvisi;

namespace PortPlanner.Services.Richieste
{
    public partial class RichiesteService
    {
        private IQueryable<Richiesta> ConPartecipanti(IQueryable<Richiesta> richieste) => richieste
            .Include(r => r.Barca).ThenInclude(b => b.Sito)
            .Include(r => r.TeamRichiedente).ThenInclude(t => t.Capogruppo)
            .Include(r => r.Dipendente).ThenInclude(d => d.Utente)
            .Include(r => r.Dipendente).ThenInclude(d => d.Team).ThenInclude(t => t.Capogruppo)
            .Include(r => r.Richiedente).ThenInclude(u => u.Dipendente).ThenInclude(d => d.Team)
            .Include(r => r.Destinatario);

        private async Task<Richiesta> CaricaDecisione(Guid richiestaId) =>
            await ConPartecipanti(_dbContext.Richieste).SingleOrDefaultAsync(r => r.Id == richiestaId)
                ?? throw new InvalidOperationException("La richiesta non esiste più.");

        private static Team TeamAttivo(Team team) => team?.DataArchiviazione == null ? team : null;

        private static void VerificaDestinatario(Richiesta richiesta)
        {
            VerificaPartecipantiPresenti(richiesta);
            var origine = TeamAttivo(richiesta.Dipendente?.Team);
            var coerente = origine == null
                ? richiesta.Destinatario?.IsSupervisore == true
                : origine.Capogruppo?.UtenteId == richiesta.DestinatarioId;
            if (!coerente)
                throw new InvalidOperationException("Il destinatario della richiesta è cambiato.");
        }

        private async Task<AssegnazioneTeam> TurnoRichiedente(Richiesta richiesta) =>
            await _dbContext.AssegnazioniTeam.SingleOrDefaultAsync(a => a.BarcaId == richiesta.BarcaId
                && a.Data == richiesta.Data && a.Slot == richiesta.Slot && a.TeamId == richiesta.TeamRichiedenteId)
                ?? throw new InvalidOperationException("Il team richiedente non è più assegnato allo slot richiesto.");

        private async Task<List<Avviso>> PreparaAvvisiAccettazione(Richiesta richiesta, Utente decisore, DateTimeOffset istante)
        {
            var origine = TeamAttivo(richiesta.Dipendente.Team);
            var nome = richiesta.Dipendente.Utente.NomeCompleto;
            var avvisi = AvvisiService.PreparaCambioPerSlot(origine, richiesta.TeamRichiedente, nome, richiesta.Barca,
                richiesta.Data, richiesta.Slot, decisore.NomeCompleto, istante).Select(x => x.Avviso).ToList();
            if (decisore.IsSupervisore && origine?.CapogruppoId is Guid capo)
            {
                var motivi = await AvvisiService.ValutaVincoli(_validazione, richiesta.Dipendente.Id,
                    richiesta.Data, richiesta.Slot, istante);
                if (motivi.Count > 0)
                    avvisi.Add(AvvisiService.PreparaVincolo(capo, nome, richiesta.Barca, richiesta.Data, richiesta.Slot,
                        decisore.NomeCompleto, istante, motivi));
            }
            if (PreparaEsito(richiesta, "accettata", decisore.NomeCompleto, istante) is { } esito)
                avvisi.Add(esito);
            return avvisi;
        }

        private static Avviso PreparaEsito(Richiesta richiesta, string esito, string mittente, DateTimeOffset istante)
        {
            var richiedente = richiesta.Richiedente?.Dipendente;
            if (richiedente == null || TeamAttivo(richiedente.Team)?.CapogruppoId != richiedente.Id)
                return null;

            var persona = richiesta.Dipendente?.Utente?.NomeCompleto ?? "Persona richiesta";
            var team = richiesta.TeamRichiedente?.Nome ?? richiesta.TeamRichiedenteNomeStorico;
            var destinazione = TeamAttivo(richiesta.Dipendente?.Team)?.Nome ?? "Supervisore";
            var dettaglio = $"{persona} · {team} → {destinazione} · {richiesta.Barca.Nome} · {richiesta.Barca.Sito.Nome}"
                + $" · {richiesta.Data:dd/MM/yyyy} · Slot {richiesta.Slot.OraInizio()} – {richiesta.Slot.OraFine()}.";
            return AvvisiService.Prepara(new CreaAvvisoCommand
            {
                CapogruppoId = richiedente.Id,
                Tipo = TipoAvvisoInformativo.EsitoRichiesta,
                Titolo = AvvisiService.Limita($"Richiesta {esito}: {persona}", 120),
                Dettaglio = AvvisiService.Limita(dettaglio, 500),
                Mittente = AvvisiService.Limita(mittente, 80),
                Data = istante,
                Link = "/Capogruppo/Avvisi"
            });
        }

        private void RegistraAvvisiDecisione(Richiesta richiesta, IEnumerable<Avviso> avvisi)
        {
            foreach (var avviso in avvisi)
            {
                avviso.DecisioneRichiestaId = richiesta.DecisioneId;
                _dbContext.Avvisi.Add(avviso);
            }
        }

        private async Task TogliAvvisiDecisione(Richiesta richiesta)
        {
            if (richiesta.DecisioneId is Guid decisione)
                _dbContext.Avvisi.RemoveRange(await _dbContext.Avvisi.Where(a => a.DecisioneRichiestaId == decisione).ToListAsync());
        }

        private static void VerificaDecisioneCorrente(Richiesta richiesta, Guid? decisioneId)
        {
            if (decisioneId.HasValue && richiesta.DecisioneId != decisioneId)
                throw new InvalidOperationException("La decisione è cambiata. L'annullamento non è più disponibile.");
        }
    }
}
