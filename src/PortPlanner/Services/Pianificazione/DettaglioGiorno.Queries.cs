using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Services.Pianificazione
{
    // Un giorno di una barca, slot per slot, con i team che si possono assegnare: la pagina 2.0.
    public class DettaglioGiornoQuery
    {
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }

        // Serve per contare solo le richieste di slot non ancora iniziati.
        public DateTimeOffset Istante { get; set; }
    }

    public class DettaglioGiornoDTO
    {
        public Guid BarcaId { get; set; }
        public string BarcaNome { get; set; }
        public string SitoNome { get; set; }
        public DateOnly Data { get; set; }

        // I giorni raggiungibili con le frecce vanno dall'arrivo alla partenza.
        public DateOnly Arrivo { get; set; }
        public DateOnly Partenza { get; set; }

        // Vuoto se nessun team gestisce la barca.
        public string TeamGestoreNome { get; set; }
        public Guid? TeamGestoreId { get; set; }

        // Sempre quattro, nell'ordine della giornata.
        public List<SlotDettaglioDTO> Slot { get; set; }

        // Tutti i team, in ordine di nome.
        public List<TeamDettaglioDTO> Team { get; set; }
    }

    public class SlotDettaglioDTO
    {
        public Slot Slot { get; set; }
        public bool NonLavorativo { get; set; }

        // Vuoto se nello slot non c'è nessun team.
        public TurnoDTO Turno { get; set; }

        // Le richieste in attesa del team dello slot, che si annullano se il turno viene tolto.
        public int RichiesteInAttesa { get; set; }
    }

    // Il team che lavora in uno slot, con le persone che ci lavorano davvero.
    public class TurnoDTO
    {
        public TeamDettaglioDTO Team { get; set; }
        public OrigineAssegnazione Origine { get; set; }

        // I siti dove lo stesso team lavora nello stesso slot con altre persone.
        public List<string> AltriSiti { get; set; }

        public List<PersonaDettaglioDTO> Persone { get; set; }

        // Le anomalie delle persone dello slot, comprese quelle di ruolo e i turni scoperti per assenza.
        public List<string> Anomalie { get; set; }
    }

    public class TeamDettaglioDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public string Capogruppo { get; set; }
        public bool Archiviato { get; set; }
        public List<PersonaDettaglioDTO> Membri { get; set; }

        // Le anomalie anagrafiche dei membri.
        public List<string> Anomalie { get; set; }
    }

    public class PersonaDettaglioDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public Ruolo Ruolo { get; set; }
        public List<string> Anomalie { get; set; }
        public bool HaAnomalia => Anomalie.Count > 0;
    }

    public partial class PianificazioneService
    {
        // Restituisce null se la barca non esiste o quel giorno non è in porto.
        public async Task<DettaglioGiornoDTO> Query(DettaglioGiornoQuery qry)
        {
            var barca = await _dbContext.Barche
                .AsNoTracking()
                .Include(b => b.Sito)
                .Include(b => b.Gestione).ThenInclude(g => g.TeamGestore)
                .SingleOrDefaultAsync(b => b.Id == qry.BarcaId);

            if (barca == null || qry.Data < barca.Arrivo || qry.Data > barca.Partenza)
                return null;

            var tuttiITeam = await _dbContext.Team
                .AsNoTracking()
                .Include(t => t.Capogruppo).ThenInclude(c => c.Utente)
                .Include(t => t.Membri).ThenInclude(m => m.Utente)
                .Include(t => t.Membri).ThenInclude(m => m.Patenti)
                .OrderBy(t => t.Nome)
                .ToListAsync();

            // I turni di quel giorno su tutte le barche: servono anche per "Anche su Sito N".
            var assegnazioni = await _dbContext.AssegnazioniTeam
                .AsNoTracking()
                .Where(a => a.Data == qry.Data)
                .Include(a => a.Barca).ThenInclude(b => b.Sito)
                .Include(a => a.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Utente)
                .Include(a => a.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Patenti)
                .Include(a => a.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Ruoli)
                .ToListAsync();

            var bloccati = await _dbContext.SlotNonLavorativi
                .AsNoTracking()
                .Where(s => s.BarcaId == barca.Id && s.Data == qry.Data)
                .Select(s => s.Slot)
                .ToListAsync();

            var teamPerId = tuttiITeam.ToDictionary(t => t.Id, t => DettaglioTeam(t, qry.Data));
            var teamOperativi = tuttiITeam.Where(t => t.DataArchiviazione == null).Select(t => teamPerId[t.Id]).ToList();
            var assenti = await Assenti(qry.Data);

            var inAttesa = await _dbContext.Richieste
                .AsNoTracking()
                .Where(r => r.BarcaId == barca.Id && r.Data == qry.Data && r.Stato == StatoRichiesta.InAttesa)
                .Select(r => new { r.Slot, r.TeamRichiedenteId })
                .ToListAsync();

            var gestoreAttivo = barca.Gestione?.TeamGestore?.DataArchiviazione == null ? barca.Gestione?.TeamGestore : null;

            return new DettaglioGiornoDTO
            {
                BarcaId = barca.Id,
                BarcaNome = barca.Nome,
                SitoNome = barca.Sito.Nome,
                Data = qry.Data,
                Arrivo = barca.Arrivo,
                Partenza = barca.Partenza,
                TeamGestoreNome = gestoreAttivo?.Nome,
                TeamGestoreId = gestoreAttivo?.Id,
                Team = teamOperativi,
                Slot = Enum.GetValues<Slot>().Select(slot =>
                {
                    var assegnazione = assegnazioni.SingleOrDefault(a => a.BarcaId == barca.Id && a.Slot == slot);

                    return new SlotDettaglioDTO
                    {
                        Slot = slot,
                        NonLavorativo = bloccati.Contains(slot),
                        RichiesteInAttesa = assegnazione == null || RichiesteTempo.InizioSlot(qry.Data, slot) <= qry.Istante
                            ? 0
                            : inAttesa.Count(r => r.Slot == slot && r.TeamRichiedenteId == assegnazione.TeamId),
                        Turno = assegnazione == null ? null : DettaglioTurno(assegnazione, teamPerId, assegnazioni, assenti)
                    };
                }).ToList()
            };
        }

        private static TeamDettaglioDTO DettaglioTeam(Team team, DateOnly data)
        {
            var membri = team.Membri
                .OrderBy(m => m.RuoloPrincipale).ThenBy(m => m.Utente.Cognome).ThenBy(m => m.Utente.Nome)
                .Select(m => (Dipendente: m, Anomalie: m.AnomalieAnagraficheAl(data)))
                .ToList();

            return new TeamDettaglioDTO
            {
                Id = team.Id,
                Nome = team.Nome,
                Capogruppo = NomeBreve(team.Capogruppo.Utente),
                Archiviato = team.DataArchiviazione != null,
                Membri = membri.Select(m => Persona(m.Dipendente, m.Dipendente.RuoloPrincipale, m.Anomalie)).ToList(),
                Anomalie = membri.SelectMany(m => m.Anomalie.Select(a => $"{a} ({NomeBreve(m.Dipendente.Utente)})")).ToList()
            };
        }

        private static TurnoDTO DettaglioTurno(AssegnazioneTeam assegnazione, Dictionary<Guid, TeamDettaglioDTO> teamPerId,
            List<AssegnazioneTeam> delGiorno, Dictionary<Guid, AssenzaDelGiornoDTO> assenti)
        {
            var persone = assegnazione.Persone
                .OrderBy(p => p.Ruolo).ThenBy(p => p.Dipendente.Utente.Cognome).ThenBy(p => p.Dipendente.Utente.Nome)
                .Select(p =>
                {
                    var anomalie = p.Dipendente.AnomalieAnagraficheAl(assegnazione.Data);
                    var diAssegnazione = p.Dipendente.AnomaliaDiAssegnazione(p.Ruolo);
                    if (diAssegnazione != null)
                        anomalie.Add(diAssegnazione);
                    // Chi è assente resta assegnato: il turno è scoperto finché il supervisore non lo sostituisce.
                    if (assenti.TryGetValue(p.DipendenteId, out var assenza))
                        anomalie.Add($"In {assenza.Tipo.ToString().ToLowerInvariant()} {assenza.Periodo} · turno scoperto");

                    return (p.Dipendente, p.Ruolo, Anomalie: anomalie);
                })
                .ToList();

            return new TurnoDTO
            {
                Team = teamPerId[assegnazione.TeamId],
                Origine = assegnazione.Origine,
                AltriSiti = delGiorno
                    .Where(a => a.TeamId == assegnazione.TeamId && a.Slot == assegnazione.Slot && a.BarcaId != assegnazione.BarcaId)
                    .OrderBy(a => a.Barca.Sito.Ordine)
                    .Select(a => a.Barca.Sito.Nome)
                    .ToList(),
                Persone = persone.Select(p => Persona(p.Dipendente, p.Ruolo, p.Anomalie)).ToList(),
                Anomalie = persone.SelectMany(p => p.Anomalie.Select(a => $"{a} ({NomeBreve(p.Dipendente.Utente)})")).ToList()
            };
        }

        private static PersonaDettaglioDTO Persona(Dipendente dipendente, Ruolo ruolo, List<string> anomalie) => new()
        {
            Id = dipendente.Id,
            Nome = $"{dipendente.Utente.Nome} {dipendente.Utente.Cognome}",
            Ruolo = ruolo,
            Anomalie = anomalie
        };

        private static string NomeBreve(Utente utente) => $"{utente.Nome[0]}. {utente.Cognome}";
    }
}
