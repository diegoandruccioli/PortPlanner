using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Services.Pianificazione
{
    // Il team di uno slot con le persone divise per ruolo: la pagina 2.1.
    public class GestioneSlotQuery
    {
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }

        // Vero per il capogruppo: di chi è di un altro team non escono il tipo di assenza e le anomalie anagrafiche.
        public bool DatiRidottiPerEsterni { get; set; }
    }

    public class GestioneSlotDTO
    {
        // Chi ha messo il team nello slot; vuoto se lo slot non ha un team.
        public OrigineAssegnazione? Origine { get; set; }

        public Guid BarcaId { get; set; }
        public string BarcaNome { get; set; }
        public string SitoNome { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }

        // Vuoti se nello slot non c'è nessun team.
        public Guid? TeamId { get; set; }
        public string TeamNome { get; set; }
        public bool TeamArchiviato { get; set; }

        public string CapogruppoNome { get; set; }

        // Vuota se il capogruppo quel giorno c'è.
        public AssenzaDelGiornoDTO AssenzaCapogruppo { get; set; }

        // Sempre tre: gruisti, mulettisti, operai.
        public List<SezioneRuoloDTO> Sezioni { get; set; } = new();
    }

    public class SezioneRuoloDTO
    {
        public Ruolo Ruolo { get; set; }
        public List<PersonaSlotDTO> Persone { get; set; }
    }

    public class PersonaSlotDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public bool Capogruppo { get; set; }
        public bool NonSvolto { get; set; }
        public PatenteRuoloDTO Patente { get; set; }
        public List<string> Anomalie { get; set; }

        // Se c'è, il turno è scoperto: la persona resta assegnata ma quel giorno non ci sarà.
        public AssenzaDelGiornoDTO Assenza { get; set; }

        // Valorizzato solo per chi è di un altro team o senza team.
        public string Provenienza { get; set; }

        // Assente, ma chi guarda non deve sapere perché né fino a quando: Assenza resta vuota.
        public bool AssenzaRiservata { get; set; }
    }

    // La patente che conta per il ruolo. Per l'operaio, che non ne ha bisogno, dice solo se ne ha una.
    public class PatenteRuoloDTO
    {
        // Vuoto per l'operaio.
        public TipoPatente? Tipo { get; set; }
        public bool Posseduta { get; set; }

        // Vuoto se la patente manca o il ruolo non ne richiede.
        public StatoPatente? Stato { get; set; }
    }

    // Chi si può mettere nello slot con un certo ruolo.
    public class CandidatiSlotQuery
    {
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Ruolo Ruolo { get; set; }

        // Serve per sapere quali richieste in attesa sono ancora valide.
        public DateTimeOffset Istante { get; set; }
    }

    public class CandidatiSlotDTO
    {
        // I membri del team dello slot e tutti gli altri, ognuno nel proprio ordine.
        public List<CandidatoDTO> Membri { get; set; }
        public List<CandidatoDTO> AltriTeam { get; set; }
    }

    // La sezione del pannello in cui compare un candidato, nell'ordine in cui si mostrano.
    public enum GruppoCandidato
    {
        Adatto,
        MenoAdatto,
        Assente,
        NonDisponibile
    }

    public class CandidatoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }

        // Vuoto per chi è senza team.
        public string TeamNome { get; set; }

        // Se c'è, la persona non si può scegliere: è un blocco vero.
        public string MotivoNonDisponibile { get; set; }
        public bool Disponibile => MotivoNonDisponibile == null;

        // Vuoto se il ruolo è tra le sue competenze. Si può scegliere lo stesso, con conferma.
        public string FuoriCompetenza { get; set; }

        // Patente del ruolo mancante o scaduta, contratto, avvisi sui turni e competenze rendono meno adatti.
        public GruppoCandidato Gruppo =>
            !Disponibile ? GruppoCandidato.NonDisponibile
            : Assenza != null ? GruppoCandidato.Assente
            : FuoriCompetenza != null || AvvisiForti.Count > 0 || Avvisi.Count > 0
                || Patente.Tipo != null && (!Patente.Posseduta || Patente.Stato == StatoPatente.Scaduta) ? GruppoCandidato.MenoAdatto
            : GruppoCandidato.Adatto;

        public PatenteRuoloDTO Patente { get; set; }

        // Chi è assente si può scegliere, ma va in fondo e chiede conferma.
        public AssenzaDelGiornoDTO Assenza { get; set; }

        // Avvisi forti e avvisi sui vincoli: non bloccano la scelta.
        public List<string> AvvisiForti { get; set; } = new();
        public List<string> Avvisi { get; set; } = new();

        // Quelli che comparirebbero accettando una richiesta in attesa: non contano nell'ordine.
        public List<string> AvvisiConRichieste { get; set; } = new();

        // Vuote per chi è a chiamata, che non ha un monte ore.
        public int? OreMancanti { get; set; }

        // Valorizzate solo se una richiesta in attesa cambierebbe le ore mancanti.
        public int? OreMancantiConRichieste { get; set; }

        // Ha tra le preferenze lo slot della ricerca. Conta solo nell'ordine, dopo le ore mancanti.
        public bool PreferisceSlot { get; set; }
    }

    public partial class PianificazioneService
    {
        private static readonly Ruolo[] OrdineSezioni = { Ruolo.Gruista, Ruolo.Muletista, Ruolo.Operaio };

        // Restituisce null se la barca non esiste, quel giorno non è in porto o lo slot non esiste.
        public async Task<GestioneSlotDTO> Query(GestioneSlotQuery qry)
        {
            var barca = await BarcaInPorto(qry.BarcaId, qry.Data, qry.Slot);
            if (barca == null)
                return null;

            var dto = new GestioneSlotDTO
            {
                BarcaId = barca.Id,
                BarcaNome = barca.Nome,
                SitoNome = barca.Sito.Nome,
                Data = qry.Data,
                Slot = qry.Slot
            };

            var assegnazione = await _dbContext.AssegnazioniTeam
                .AsNoTracking()
                .Where(a => a.BarcaId == qry.BarcaId && a.Data == qry.Data && a.Slot == qry.Slot)
                .Include(a => a.Team).ThenInclude(t => t.Capogruppo).ThenInclude(c => c.Utente)
                .Include(a => a.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Utente)
                .Include(a => a.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Patenti)
                .Include(a => a.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Ruoli)
                .Include(a => a.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Team)
                .SingleOrDefaultAsync();
            if (assegnazione == null)
                return dto;

            dto.TeamId = assegnazione.TeamId;
            dto.Origine = assegnazione.Origine;
            dto.TeamNome = assegnazione.Team.Nome;
            dto.TeamArchiviato = assegnazione.Team.DataArchiviazione != null;
            dto.CapogruppoNome = assegnazione.Team.Capogruppo?.Utente.NomeCompleto ?? assegnazione.Team.CapogruppoStorico;
            var assenti = await Assenti(qry.Data);
            dto.AssenzaCapogruppo = dto.TeamArchiviato ? null : assenti.GetValueOrDefault(assegnazione.Team.CapogruppoId.Value);
            dto.Sezioni = OrdineSezioni.Select(ruolo => new SezioneRuoloDTO
            {
                Ruolo = ruolo,
                Persone = assegnazione.Persone
                    .Where(p => p.Ruolo == ruolo)
                    .OrderBy(p => GruppoPatente(PatentePer(p.Dipendente, ruolo, qry.Data)))
                    .ThenBy(p => p.Dipendente.Utente.Cognome).ThenBy(p => p.Dipendente.Utente.Nome)
                    .Select(p => PersonaNelloSlot(p, assegnazione.Team, qry, assenti.GetValueOrDefault(p.DipendenteId)))
                    .ToList()
            }).ToList();

            return dto;
        }

        // Restituisce null se lo slot non esiste o non ha un team.
        public async Task<CandidatiSlotDTO> Query(CandidatiSlotQuery qry)
        {
            if (await BarcaInPorto(qry.BarcaId, qry.Data, qry.Slot) == null || !Enum.IsDefined(qry.Ruolo))
                return null;

            var assegnazione = await _dbContext.AssegnazioniTeam
                .AsNoTracking()
                .Include(a => a.Team)
                .Include(a => a.Persone)
                .SingleOrDefaultAsync(a => a.BarcaId == qry.BarcaId && a.Data == qry.Data && a.Slot == qry.Slot);
            if (assegnazione == null || assegnazione.Team.DataArchiviazione != null)
                return null;

            var dipendenti = await _dbContext.Dipendenti
                .AsNoTracking()
                .Include(d => d.Utente)
                .Include(d => d.Team)
                .Include(d => d.Ruoli)
                .Include(d => d.Patenti)
                .ToListAsync();

            var nelloSlot = assegnazione.Persone.ToDictionary(p => p.DipendenteId, p => p.Ruolo);
            var occupati = await OccupatiAltrove(qry.BarcaId, qry.Data, qry.Slot);

            var assenti = await Assenti(qry.Data);

            // Una sola lettura per tutti: chi ha scelto questo slot tra i preferiti.
            var preferiscono = (await _dbContext.PreferenzeSlot
                .AsNoTracking()
                .Where(p => p.Slot == qry.Slot)
                .Select(p => p.DipendenteId)
                .ToListAsync()).ToHashSet();

            var candidati = new List<(Dipendente Dipendente, CandidatoDTO Candidato)>();
            foreach (var dipendente in dipendenti)
            {
                var candidato = new CandidatoDTO
                {
                    Id = dipendente.Id,
                    Nome = dipendente.Utente.NomeCompleto,
                    TeamNome = dipendente.Team?.Nome,
                    Patente = PatentePer(dipendente, qry.Ruolo, qry.Data),
                    FuoriCompetenza = dipendente.AnomaliaDiCompetenza(qry.Ruolo)
                };

                if (nelloSlot.TryGetValue(dipendente.Id, out var ruolo))
                    candidato.MotivoNonDisponibile = $"Già nello slot come {ruolo.ToString().ToLowerInvariant()}";
                else if (occupati.TryGetValue(dipendente.Id, out var sito))
                    candidato.MotivoNonDisponibile = $"Occupato {sito}";
                else
                {
                    candidato.Assenza = assenti.GetValueOrDefault(dipendente.Id);
                    candidato.PreferisceSlot = preferiscono.Contains(dipendente.Id);
                    await Valuta(candidato, dipendente, qry);
                }

                candidati.Add((dipendente, candidato));
            }

            return new CandidatiSlotDTO
            {
                Membri = Ordina(candidati.Where(c => c.Dipendente.TeamId == assegnazione.TeamId)),
                AltriTeam = Ordina(candidati.Where(c => c.Dipendente.TeamId != assegnazione.TeamId))
            };
        }

        private async Task Valuta(CandidatoDTO candidato, Dipendente dipendente, CandidatiSlotQuery qry)
        {
            var esito = await _validazione.Query(new ValutaTurnoQuery
            {
                DipendenteId = dipendente.Id,
                Data = qry.Data,
                Slot = qry.Slot,
                Istante = qry.Istante
            });
            // L'assenza ha il suo posto (candidato.Assenza, con il periodo): qui restano solo gli avvisi del contratto.
            candidato.AvvisiForti = esito.AvvisiForti
                .Where(a => a.Tipo == TipoAvviso.ContrattoNonValido)
                .Select(a => a.Testo)
                .ToList();
            candidato.Avvisi = esito.Avvisi.Select(a => a.Testo).ToList();
            candidato.AvvisiConRichieste = esito.AvvisiConRichieste.Select(a => a.Testo).ToList();

            var ore = await _validazione.Query(new RiepilogoOreQuery
            {
                DipendenteId = dipendente.Id,
                Data = qry.Data,
                Istante = qry.Istante
            });
            if (ore.MonteOre == null)
                return;

            candidato.OreMancanti = Math.Max(0, ore.MonteOre.Value - ore.OreSettimana);
            var conRichieste = Math.Max(0, ore.MonteOre.Value - ore.OreSettimanaConRichieste);
            if (conRichieste != candidato.OreMancanti)
                candidato.OreMancantiConRichieste = conRichieste;
        }

        private async Task<Dictionary<Guid, AssenzaDelGiornoDTO>> Assenti(DateOnly data) =>
            (await _assenze.Query(new AssenzeDelGiornoQuery { Data = data })).ToDictionary(a => a.DipendenteId);

        // Prima la sezione, poi l'ordine delle specifiche: patente del ruolo, vincoli, ore da completare,
        // preferenza di slot, alfabetico. La preferenza non cambia la sezione, solo la posizione dentro la sezione.
        private static List<CandidatoDTO> Ordina(IEnumerable<(Dipendente Dipendente, CandidatoDTO Candidato)> candidati) =>
            candidati
                .OrderBy(c => c.Candidato.Gruppo)
                .ThenBy(c => GruppoPatente(c.Candidato.Patente))
                .ThenBy(c => c.Candidato.AvvisiForti.Count > 0 ? 2 : c.Candidato.Avvisi.Count > 0 ? 1 : 0)
                .ThenByDescending(c => c.Candidato.OreMancanti ?? 0)
                .ThenByDescending(c => c.Candidato.PreferisceSlot)
                .ThenBy(c => c.Dipendente.Utente.Cognome).ThenBy(c => c.Dipendente.Utente.Nome)
                .Select(c => c.Candidato)
                .ToList();

        // Gruisti e mulettisti: valida (anche se in scadenza), scaduta, senza.
        // Operai: prima chi non ha patenti, per lasciare i patentati agli altri ruoli.
        internal static int GruppoPatente(PatenteRuoloDTO patente)
        {
            if (patente.Tipo == null)
                return patente.Posseduta ? 1 : 0;
            if (!patente.Posseduta)
                return 2;

            return patente.Stato == StatoPatente.Scaduta ? 1 : 0;
        }

        internal static PatenteRuoloDTO PatentePer(Dipendente dipendente, Ruolo ruolo, DateOnly data)
        {
            var tipo = ruolo.PatenteRichiesta();
            if (tipo == null)
                return new PatenteRuoloDTO { Posseduta = dipendente.Patenti.Count > 0 };

            var patente = dipendente.Patenti.SingleOrDefault(p => p.Tipo == tipo);

            return new PatenteRuoloDTO { Tipo = tipo, Posseduta = patente != null, Stato = patente?.StatoAl(data) };
        }

        private static PersonaSlotDTO PersonaNelloSlot(AssegnazionePersona assegnazione, Team team, GestioneSlotQuery qry,
            AssenzaDelGiornoDTO assenza)
        {
            var dipendente = assegnazione.Dipendente;
            var esterno = dipendente.TeamId != team.Id;
            var ridotti = esterno && qry.DatiRidottiPerEsterni;

            // Con i dati ridotti resta solo ciò che riguarda il ruolo ricoperto nello slot.
            var diRuolo = dipendente.AnomaliaDiAssegnazione(assegnazione.Ruolo);
            var anomalie = !ridotti ? dipendente.AnomalieDiTurno(assegnazione.Ruolo, qry.Data)
                : diRuolo == null ? new List<string>() : new List<string> { diRuolo };

            return new PersonaSlotDTO
            {
                Id = dipendente.Id,
                Nome = dipendente.Utente.NomeCompleto,
                Capogruppo = team.CapogruppoId == dipendente.Id,
                NonSvolto = assegnazione.NonSvolto,
                Patente = PatentePer(dipendente, assegnazione.Ruolo, qry.Data),
                Anomalie = anomalie,
                Assenza = ridotti ? null : assenza,
                AssenzaRiservata = ridotti && assenza != null,
                Provenienza = esterno && qry.DatiRidottiPerEsterni ? dipendente.Team?.Nome ?? "Senza team" : null
            };
        }

        private async Task<Barca> BarcaInPorto(Guid barcaId, DateOnly data, Slot slot)
        {
            if (!Enum.IsDefined(slot))
                return null;

            var barca = await _dbContext.Barche
                .AsNoTracking()
                .Include(b => b.Sito)
                .SingleOrDefaultAsync(b => b.Id == barcaId);

            return barca == null || data < barca.Arrivo || data > barca.Partenza ? null : barca;
        }
    }
}
