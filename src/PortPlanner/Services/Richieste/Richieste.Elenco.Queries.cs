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

    public class RichiesteRicevuteQuery
    {
        public Guid? CapogruppoId { get; set; }
        public DateTimeOffset Istante { get; set; }
        public StatoRichiesta Stato { get; set; } = StatoRichiesta.InAttesa;
        public GiorniRichieste Giorni { get; set; } = GiorniRichieste.Prossimi7;
        public string Persona { get; set; }
        public Guid? TeamRichiedente { get; set; }
        public Guid? TeamPersona { get; set; }
        public Guid? Destinatario { get; set; }
    }

    public class ContaRichiesteInAttesaQuery
    {
        public Guid? CapogruppoId { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class OpzioneRichiestaDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
    }

    public class RigaRichiestaDTO
    {
        public Guid Id { get; set; }
        public string Persona { get; set; }
        public Ruolo Ruolo { get; set; }
        public string TeamPersona { get; set; }
        public string TeamRichiedente { get; set; }
        public string Richiedente { get; set; }
        public bool InviataDalSupervisore { get; set; }
        public string Destinatario { get; set; }
        public string TeamDestinatario { get; set; }
        public string Barca { get; set; }
        public string Sito { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public StatoRichiesta Stato { get; set; }
        public bool Scaduta { get; set; }
        public string Decisore { get; set; }
        public bool DecisaDalSupervisore { get; set; }
        public DateTimeOffset? DecisaIl { get; set; }
        public AssenzaDelGiornoDTO AssenzaDestinatario { get; set; }
        public bool TurnoSovrapposto { get; set; }
        public IReadOnlyList<string> Avvisi { get; set; }
    }

    public class ElencoRichiesteDTO
    {
        public IReadOnlyList<RigaRichiestaDTO> Righe { get; set; }
        public IReadOnlyDictionary<StatoRichiesta, int> Contatori { get; set; }
        public IReadOnlyList<OpzioneRichiestaDTO> TeamRichiedenti { get; set; }
        public IReadOnlyList<OpzioneRichiestaDTO> TeamPersone { get; set; }
        public IReadOnlyList<OpzioneRichiestaDTO> Destinatari { get; set; }
    }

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

        public async Task<int> Query(ContaRichiesteInAttesaQuery qry)
        {
            var richieste = await RichiesteVisibili(qry.CapogruppoId)
                .Where(r => r.Stato == StatoRichiesta.InAttesa)
                .Select(r => new { r.Data, r.Slot })
                .ToListAsync();
            return richieste.Count(r => RichiesteTempo.InizioSlot(r.Data, r.Slot) > qry.Istante);
        }

        public async Task<ElencoRichiesteDTO> Query(RichiesteRicevuteQuery qry)
        {
            var oggi = RichiesteTempo.OggiAl(qry.Istante);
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
            StatoRichiesta Effettivo(StatoRichiesta stato, DateOnly data, Slot slot) =>
                stato == StatoRichiesta.InAttesa && RichiesteTempo.InizioSlot(data, slot) <= qry.Istante
                    ? StatoRichiesta.Rifiutata : stato;
            var statiEffettivi = dati.ToDictionary(r => r.Id, r => Effettivo(r.Stato, r.Data, r.Slot));
            var contatori = dati.GroupBy(r => statiEffettivi[r.Id]).ToDictionary(g => g.Key, g => g.Count());
            var selezionate = dati.Where(r => statiEffettivi[r.Id] == qry.Stato).ToList();
            if (qry.Stato != StatoRichiesta.InAttesa)
                selezionate.Reverse();

            var assenze = !qry.CapogruppoId.HasValue && selezionate.Count > 0
                ? await Assenza.DelGiorno(_dbContext, new AssenzeDelGiornoQuery { Data = oggi })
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
                var statoEffettivo = statiEffettivi[r.Id];
                var avvisi = !qry.CapogruppoId.HasValue && statoEffettivo == StatoRichiesta.InAttesa && r.DipendenteId is Guid persona
                    ? await AvvisiService.ValutaVincoli(_dbContext, persona, r.Data, r.Slot, qry.Istante)
                    : new List<string>();
                righe.Add(new RigaRichiestaDTO
                {
                    Id = r.Id,
                    Persona = r.Persona?.NomeCompleto ?? "Persona non più disponibile",
                    Ruolo = r.Ruolo,
                    TeamPersona = r.TeamPersona,
                    TeamRichiedente = r.TeamRichiedente,
                    Richiedente = r.Richiedente?.NomeCompleto,
                    InviataDalSupervisore = r.Richiedente?.IsSupervisore == true,
                    Destinatario = r.Destinatario?.NomeCompleto,
                    TeamDestinatario = r.TeamDestinatario,
                    Barca = r.Barca,
                    Sito = r.Sito,
                    Data = r.Data,
                    Slot = r.Slot,
                    Stato = statoEffettivo,
                    Scaduta = r.Stato == StatoRichiesta.InAttesa && statoEffettivo == StatoRichiesta.Rifiutata,
                    Decisore = r.Decisore?.NomeCompleto,
                    DecisaDalSupervisore = r.Decisore?.IsSupervisore == true,
                    DecisaIl = r.DecisaIl,
                    AssenzaDestinatario = assenze.FirstOrDefault(a => a.DipendenteId == r.Capogruppo),
                    TurnoSovrapposto = sovrapposizioni.Contains(
                        (r.DipendenteId.GetValueOrDefault(), r.TeamPersonaId.GetValueOrDefault(), r.Data, r.Slot)),
                    Avvisi = avvisi
                });
            }

            return new ElencoRichiesteDTO
            {
                Righe = righe,
                Contatori = contatori,
                TeamRichiedenti = Opzioni(scelte.Select(r => new OpzioneRichiestaDTO
                {
                    Id = r.TeamRichiedente,
                    Nome = r.NomeRichiedente
                })),
                TeamPersone = Opzioni(scelte.Select(r => new OpzioneRichiestaDTO
                {
                    Id = r.TeamPersona.GetValueOrDefault(),
                    Nome = r.NomeTeamPersona
                })),
                Destinatari = Opzioni(scelte.Select(r => new OpzioneRichiestaDTO
                {
                    Id = r.DestinatarioId.GetValueOrDefault(),
                    Nome = new Utente { Nome = r.NomeDestinatario, Cognome = r.CognomeDestinatario }.NomeCompleto
                }))
            };
        }

        private static List<OpzioneRichiestaDTO> Opzioni(IEnumerable<OpzioneRichiestaDTO> opzioni) =>
            opzioni.Where(x => x.Id != Guid.Empty && !string.IsNullOrWhiteSpace(x.Nome))
                .DistinctBy(x => x.Id).OrderBy(x => x.Nome).ToList();
    }
}
