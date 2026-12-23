using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Richieste
{
    public enum GiorniRichieste { Prossimi7, Oggi, Prossimi31, Tutti }

    public record RichiesteRicevuteQuery(Guid? CapogruppoId, DateTimeOffset Istante,
        StatoRichiesta Stato = StatoRichiesta.InAttesa, GiorniRichieste Giorni = GiorniRichieste.Prossimi7,
        string Persona = null, Guid? TeamRichiedente = null, Guid? TeamPersona = null, Guid? Destinatario = null);

    public record ContaRichiesteInAttesaQuery(Guid? CapogruppoId);
    public record OpzioneRichiestaDTO(Guid Id, string Nome);
    public record RigaRichiestaDTO(Guid Id, string Persona, Ruolo Ruolo, string TeamPersona, string TeamRichiedente,
        string Richiedente, bool InviataDalSupervisore, string Destinatario, string TeamDestinatario,
        string Barca, string Sito, DateOnly Data, Slot Slot, StatoRichiesta Stato, string Decisore,
        bool DecisaDalSupervisore, DateTimeOffset? DecisaIl, AssenzaDelGiornoDTO AssenzaDestinatario,
        bool TurnoSovrapposto, IReadOnlyList<string> Avvisi);
    public record ElencoRichiesteDTO(IReadOnlyList<RigaRichiestaDTO> Righe, IReadOnlyDictionary<StatoRichiesta, int> Contatori,
        IReadOnlyList<OpzioneRichiestaDTO> TeamRichiedenti, IReadOnlyList<OpzioneRichiestaDTO> TeamPersone,
        IReadOnlyList<OpzioneRichiestaDTO> Destinatari);

    public partial class RichiesteService
    {
        private IQueryable<Richiesta> RichiesteVisibili(Guid? capogruppoId)
        {
            var richieste = _dbContext.Richieste.AsNoTracking().Where(r =>
                r.Stato == StatoRichiesta.InAttesa || r.Stato == StatoRichiesta.Accettata
                || r.Stato == StatoRichiesta.Rifiutata || r.Stato == StatoRichiesta.Scaduta);
            return capogruppoId.HasValue
                ? richieste.Where(r => r.Destinatario.Dipendente.Id == capogruppoId)
                : richieste;
        }

        public Task<int> Query(ContaRichiesteInAttesaQuery qry) =>
            RichiesteVisibili(qry.CapogruppoId).CountAsync(r => r.Stato == StatoRichiesta.InAttesa);

        public async Task<ElencoRichiesteDTO> Query(RichiesteRicevuteQuery qry)
        {
            var oggi = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(qry.Istante, RichiesteTempo.FusoOrario).DateTime);
            var accessibili = RichiesteVisibili(qry.CapogruppoId);
            var scelte = await accessibili.Select(r => new
            {
                TeamRichiedente = r.TeamRichiedenteId ?? r.TeamRichiedenteIdStorico,
                NomeRichiedente = r.TeamRichiedente.Nome ?? r.TeamRichiedenteNomeStorico,
                TeamPersona = r.Dipendente.TeamId, NomeTeamPersona = r.Dipendente.Team.Nome,
                r.DestinatarioId, NomeDestinatario = r.Destinatario.Nome, CognomeDestinatario = r.Destinatario.Cognome
            }).Distinct().ToListAsync();

            var richieste = accessibili;
            if (qry.Giorni != GiorniRichieste.Tutti)
            {
                var al = oggi.AddDays(qry.Giorni switch { GiorniRichieste.Oggi => 0, GiorniRichieste.Prossimi31 => 30, _ => 6 });
                richieste = richieste.Where(r => r.Data >= oggi && r.Data <= al);
            }
            if (qry.TeamRichiedente is Guid team)
                richieste = richieste.Where(r => (r.TeamRichiedenteId ?? r.TeamRichiedenteIdStorico) == team);
            if (!qry.CapogruppoId.HasValue && qry.TeamPersona is Guid teamPersona)
                richieste = richieste.Where(r => r.Dipendente.TeamId == teamPersona);
            if (!qry.CapogruppoId.HasValue && qry.Destinatario is Guid destinatario)
                richieste = richieste.Where(r => r.DestinatarioId == destinatario);

            var dati = await richieste.OrderBy(r => r.Data).ThenBy(r => r.Slot).ThenBy(r => r.Id).Select(r => new
            {
                r.Id, r.Data, r.Slot, r.Stato, r.Ruolo, r.DecisaIl, r.DipendenteId, r.DestinatarioId,
                Persona = r.DipendenteId == null ? null : new Utente { Nome = r.Dipendente.Utente.Nome, Cognome = r.Dipendente.Utente.Cognome },
                TeamPersona = r.Dipendente.Team.Nome, TeamPersonaId = r.Dipendente.TeamId,
                TeamRichiedente = r.TeamRichiedente.Nome ?? r.TeamRichiedenteNomeStorico,
                Richiedente = r.RichiedenteId == null ? null : new Utente
                    { Nome = r.Richiedente.Nome, Cognome = r.Richiedente.Cognome, IsSupervisore = r.Richiedente.IsSupervisore },
                Destinatario = r.DestinatarioId == null ? null : new Utente { Nome = r.Destinatario.Nome, Cognome = r.Destinatario.Cognome },
                Capogruppo = r.Destinatario.Dipendente == null ? (Guid?)null : r.Destinatario.Dipendente.Id,
                TeamDestinatario = r.Destinatario.Dipendente.Team.Nome,
                Decisore = r.DecisoreId == null ? null : new Utente
                    { Nome = r.Decisore.Nome, Cognome = r.Decisore.Cognome, IsSupervisore = r.Decisore.IsSupervisore },
                Barca = r.Barca.Nome, Sito = r.Barca.Sito.Nome
            }).ToListAsync();

            var ricerca = qry.Persona?.Trim();
            if (!string.IsNullOrEmpty(ricerca))
                dati = dati.Where(r => r.Persona?.NomeCompleto.Contains(ricerca, StringComparison.CurrentCultureIgnoreCase) == true).ToList();
            var contatori = dati.GroupBy(r => r.Stato).ToDictionary(g => g.Key, g => g.Count());
            var selezionate = dati.Where(r => r.Stato == qry.Stato).ToList();
            if (qry.Stato != StatoRichiesta.InAttesa)
                selezionate.Reverse();

            var assenze = !qry.CapogruppoId.HasValue && selezionate.Count > 0
                ? await new AssenzeService(_dbContext).Query(new AssenzeDelGiornoQuery { Data = oggi })
                : new List<AssenzaDelGiornoDTO>();
            var sovrapposizioni = new HashSet<(Guid Dipendente, Guid Team, DateOnly Data, Slot Slot)>();
            if (qry.CapogruppoId.HasValue && qry.Stato == StatoRichiesta.InAttesa && selezionate.Count > 0)
            {
                var ids = selezionate.Select(r => r.DipendenteId).Distinct().ToList();
                var dal = selezionate.Min(r => r.Data);
                var al = selezionate.Max(r => r.Data);
                var assegnati = await _dbContext.AssegnazioniPersone.AsNoTracking()
                    .Where(p => ids.Contains(p.DipendenteId) && !p.NonSvolto
                        && p.AssegnazioneTeam.Data >= dal && p.AssegnazioneTeam.Data <= al)
                    .Select(p => new { p.DipendenteId, p.AssegnazioneTeam.TeamId, p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot })
                    .ToListAsync();
                sovrapposizioni = assegnati.Select(p => (p.DipendenteId, p.TeamId, p.Data, p.Slot)).ToHashSet();
            }

            var righe = new List<RigaRichiestaDTO>();
            foreach (var r in selezionate)
            {
                var avvisi = !qry.CapogruppoId.HasValue && r.Stato == StatoRichiesta.InAttesa && r.DipendenteId is Guid persona
                    ? await AvvisiService.ValutaVincoli(_validazione, persona, r.Data, r.Slot, qry.Istante)
                    : new List<string>();
                righe.Add(new(r.Id, r.Persona?.NomeCompleto ?? "Persona non più disponibile", r.Ruolo, r.TeamPersona,
                    r.TeamRichiedente, r.Richiedente?.NomeCompleto, r.Richiedente?.IsSupervisore == true,
                    r.Destinatario?.NomeCompleto, r.TeamDestinatario, r.Barca, r.Sito, r.Data, r.Slot, r.Stato,
                    r.Decisore?.NomeCompleto, r.Decisore?.IsSupervisore == true, r.DecisaIl,
                    assenze.FirstOrDefault(a => a.DipendenteId == r.Capogruppo),
                    sovrapposizioni.Contains((r.DipendenteId.GetValueOrDefault(), r.TeamPersonaId.GetValueOrDefault(), r.Data, r.Slot)), avvisi));
            }

            return new(righe, contatori,
                Opzioni(scelte.Select(r => new OpzioneRichiestaDTO(r.TeamRichiedente, r.NomeRichiedente))),
                Opzioni(scelte.Select(r => new OpzioneRichiestaDTO(r.TeamPersona.GetValueOrDefault(), r.NomeTeamPersona))),
                Opzioni(scelte.Select(r => new OpzioneRichiestaDTO(r.DestinatarioId.GetValueOrDefault(),
                    new Utente { Nome = r.NomeDestinatario, Cognome = r.CognomeDestinatario }.NomeCompleto))));
        }

        private static List<OpzioneRichiestaDTO> Opzioni(IEnumerable<OpzioneRichiestaDTO> opzioni) =>
            opzioni.Where(x => x.Id != Guid.Empty && !string.IsNullOrWhiteSpace(x.Nome))
                .DistinctBy(x => x.Id).OrderBy(x => x.Nome).ToList();
    }
}
