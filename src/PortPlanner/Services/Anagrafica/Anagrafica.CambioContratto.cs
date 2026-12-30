using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Anagrafica
{
    public class AnteprimaCambioContrattoQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Oggi { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class AnteprimaCambioContrattoDTO
    {
        public Guid Id { get; set; }
        public string Nome { get; set; }
        public TipoContratto TipoAttuale { get; set; }
        public int? OreAttuali { get; set; }
        public TipoContratto NuovoTipo { get; set; }
        public string TeamCapogruppoBloccante { get; set; }
        public int TurniFuturi { get; set; }
        public IReadOnlyList<TurnoConAvvisoDTO> TurniConAvviso { get; set; }
        public int DisponibilitaDaCancellare { get; set; }
        public string Versione { get; set; }
    }

    public class CambiaContrattoCommand
    {
        public Guid DipendenteId { get; set; }
        public TipoContratto NuovoTipo { get; set; }
        public int? OreSettimanali { get; set; }
        public string Versione { get; set; }
        public DateOnly Oggi { get; set; }
        public DateTimeOffset Istante { get; set; }
        public string Mittente { get; set; }
    }

    public class CambiaContrattoDTO
    {
        public string Nome { get; set; }
        public TipoContratto NuovoTipo { get; set; }
        public int? OreSettimanali { get; set; }
        public int TurniConAvviso { get; set; }
        public string Versione { get; set; }
        public string Snapshot { get; set; }
    }

    public class AnnullaCambioContrattoCommand
    {
        public Guid DipendenteId { get; set; }
        public string Snapshot { get; set; }
        public string Versione { get; set; }
        public DateOnly Oggi { get; set; }
        public DateTimeOffset Istante { get; set; }
    }

    public class RigaDisponibilitaCambioSnapshot
    {
        public DateOnly Data { get; set; }
        public bool Disponibile { get; set; }
    }

    public class CambioContrattoSnapshotDTO
    {
        public Guid DipendenteId { get; set; }
        public TipoContratto ContrattoPrecedente { get; set; }
        public int? OrePrecedenti { get; set; }
        public TipoContratto? TipoPrecedente { get; set; }
        public int? OreSettimanaliPrecedenti { get; set; }
        public DateOnly? DataCambioPrecedente { get; set; }
        public int StraordinariPregressi { get; set; }
        public int? AnnoStraordinariPregressi { get; set; }
        public IReadOnlyList<RigaDisponibilitaCambioSnapshot> DisponibilitaCancellata { get; set; }
        public Guid? IdNotifica { get; set; }
        public Guid? IdAvviso { get; set; }
    }

    public partial class AnagraficaService
    {
        public async Task<AnteprimaCambioContrattoDTO> Query(AnteprimaCambioContrattoQuery qry)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            var d = await _dbContext.Dipendenti.AsNoTracking()
                .Include(x => x.Utente).Include(x => x.Team)
                .SingleOrDefaultAsync(x => x.Id == qry.DipendenteId);
            if (d == null)
                return null;

            var team = d.Team?.DataArchiviazione == null ? d.Team : null;
            var nuovoTipo = d.TipoContratto == TipoContratto.AContratto
                ? TipoContratto.AChiamata
                : TipoContratto.AContratto;
            var bloccante = team != null && team.CapogruppoId == d.Id && nuovoTipo == TipoContratto.AChiamata
                ? team.Nome
                : null;
            var contrattoIpotetico = new DatiContratto
            {
                Tipo = nuovoTipo,
                OreSettimanali = nuovoTipo == TipoContratto.AContratto ? 36 : null
            };
            var turniAnteprima = await ValidazioneService.AvvisiTurniFuturi(_dbContext, new AvvisiTurniFuturiQuery
            {
                DipendenteId = d.Id,
                Contratto = contrattoIpotetico,
                Istante = qry.Istante
            });
            var turniFuturi = await _dbContext.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.DipendenteId == d.Id && p.NonSvolto == false)
                .Select(p => p.AssegnazioneTeam)
                .CountAsync(a => RichiesteTempo.FineSlot(a.Data, a.Slot) > qry.Istante);
            var disponibilitaDaCancellare = nuovoTipo == TipoContratto.AContratto
                ? await _dbContext.DisponibilitaGiorni.CountAsync(r =>
                    r.DipendenteId == d.Id && r.Data >= qry.Oggi)
                : 0;
            var anteprima = new AnteprimaCambioContrattoDTO
            {
                Id = d.Id,
                Nome = d.Utente.NomeCompleto,
                TipoAttuale = d.TipoContratto,
                OreAttuali = d.OreSettimanali,
                NuovoTipo = nuovoTipo,
                TeamCapogruppoBloccante = bloccante,
                TurniFuturi = turniFuturi,
                TurniConAvviso = turniAnteprima,
                DisponibilitaDaCancellare = disponibilitaDaCancellare
            };
            anteprima.Versione = CalcolaVersioneAnteprima(d, team, anteprima);
            return anteprima;
        }

        public async Task<CambiaContrattoDTO> Handle(CambiaContrattoCommand cmd)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            var d = await _dbContext.Dipendenti
                .Include(x => x.Utente)
                .Include(x => x.Team)
                .SingleOrDefaultAsync(x => x.Id == cmd.DipendenteId);
            if (d == null)
                throw new OperazioneNonConsentitaException("Il dipendente non esiste.");
            if (!Enum.IsDefined(cmd.NuovoTipo))
                throw new OperazioneNonConsentitaException("Il tipo di contratto non è definito.");
            if (cmd.NuovoTipo == d.TipoContratto)
            {
                var gia = d.TipoContratto == TipoContratto.AContratto
                    ? "Il lavoratore è già a contratto."
                    : "Il lavoratore è già a chiamata.";
                throw new OperazioneNonConsentitaException(gia);
            }
            if (cmd.NuovoTipo == TipoContratto.AContratto && cmd.OreSettimanali is not (36 or 38))
                throw new OperazioneNonConsentitaException("Seleziona 36 o 38 ore settimanali.");

            var team = d.Team?.DataArchiviazione == null ? d.Team : null;
            if (team != null && team.CapogruppoId == d.Id && cmd.NuovoTipo == TipoContratto.AChiamata)
                throw new OperazioneNonConsentitaException(
                    $"Per passare {d.Utente.NomeCompleto} a chiamata scegli prima un nuovo capogruppo del {team.Nome}.");

            var contrattoIpotetico = new DatiContratto
            {
                Tipo = cmd.NuovoTipo,
                OreSettimanali = cmd.NuovoTipo == TipoContratto.AContratto ? cmd.OreSettimanali : null
            };
            var turniAnteprima = await ValidazioneService.AvvisiTurniFuturi(_dbContext, new AvvisiTurniFuturiQuery
            {
                DipendenteId = d.Id,
                Contratto = contrattoIpotetico,
                Istante = cmd.Istante
            });
            var turniFuturi = await _dbContext.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.DipendenteId == d.Id && p.NonSvolto == false)
                .Select(p => p.AssegnazioneTeam)
                .CountAsync(a => RichiesteTempo.FineSlot(a.Data, a.Slot) > cmd.Istante);
            var disponibilitaDaCancellare = cmd.NuovoTipo == TipoContratto.AContratto
                ? await _dbContext.DisponibilitaGiorni.CountAsync(r =>
                    r.DipendenteId == d.Id && r.Data >= cmd.Oggi)
                : 0;
            var anteprima = new AnteprimaCambioContrattoDTO
            {
                Id = d.Id,
                Nome = d.Utente.NomeCompleto,
                TipoAttuale = d.TipoContratto,
                OreAttuali = d.OreSettimanali,
                NuovoTipo = cmd.NuovoTipo,
                TeamCapogruppoBloccante = team != null && team.CapogruppoId == d.Id && cmd.NuovoTipo == TipoContratto.AChiamata
                    ? team.Nome
                    : null,
                TurniFuturi = turniFuturi,
                TurniConAvviso = turniAnteprima,
                DisponibilitaDaCancellare = disponibilitaDaCancellare
            };
            anteprima.Versione = CalcolaVersioneAnteprima(d, team, anteprima);
            if (cmd.Versione != anteprima.Versione)
                throw new OperazioneNonConsentitaException("Le conseguenze sono cambiate. Verifica di nuovo i dati prima di confermare.");

            var contrattoPrecedente = d.TipoContratto;
            var orePrecedenti = d.OreSettimanali;
            var tipoPrecedente = d.TipoContrattoPrecedente;
            var oreSettimanaliPrecedenti = d.OreSettimanaliPrecedenti;
            var dataCambioPrecedente = d.DataCambioContratto;
            var pregressiPrecedenti = d.StraordinariPregressi;
            var annoPregressiPrecedente = d.AnnoStraordinariPregressi;

            var righeDisponibilita = await _dbContext.DisponibilitaGiorni
                .Where(r => r.DipendenteId == d.Id && r.Data >= cmd.Oggi)
                .ToListAsync();
            var disponibilitaCancellata = righeDisponibilita
                .Select(r => new RigaDisponibilitaCambioSnapshot { Data = r.Data, Disponibile = r.Disponibile })
                .ToList();

            if (d.TipoContratto == TipoContratto.AContratto)
            {
                d.StraordinariPregressi = await ValidazioneService.StraordinariPrimaDi(_dbContext, new StraordinariPrimaDiQuery
                {
                    DipendenteId = d.Id,
                    Anno = cmd.Oggi.Year,
                    Prima = cmd.Oggi
                });
                d.AnnoStraordinariPregressi = cmd.Oggi.Year;
            }

            d.TipoContrattoPrecedente = contrattoPrecedente;
            d.OreSettimanaliPrecedenti = orePrecedenti;
            d.DataCambioContratto = cmd.Oggi;
            d.TipoContratto = cmd.NuovoTipo;
            d.OreSettimanali = cmd.NuovoTipo == TipoContratto.AContratto ? cmd.OreSettimanali : null;

            if (cmd.NuovoTipo == TipoContratto.AContratto)
                _dbContext.DisponibilitaGiorni.RemoveRange(righeDisponibilita);

            var notifica = NotificheService.Prepara(new CreaNotificaCommand
            {
                DipendenteId = d.Id,
                Tipo = TipoNotifica.ContrattoCambiato,
                Titolo = "Contratto cambiato",
                Dettaglio = cmd.NuovoTipo == TipoContratto.AChiamata
                    ? "Ora sei a chiamata. Imposta la tua disponibilità dalla sezione Disponibilità."
                    : $"Ora sei a contratto: {cmd.OreSettimanali} h a settimana.",
                Link = cmd.NuovoTipo == TipoContratto.AChiamata
                    ? "/Dipendente/Disponibilita"
                    : "/Dipendente/Profilo",
                Data = cmd.Istante
            });
            _dbContext.Notifiche.Add(notifica);

            Avviso avviso = null;
            if (team != null && team.CapogruppoId.HasValue && team.CapogruppoId.Value != d.Id)
            {
                var turniConAvviso = anteprima.TurniConAvviso.Count;
                var descrizione = turniConAvviso == 0
                    ? "nessun turno con avviso"
                    : turniConAvviso == 1 ? "1 turno con avviso" : $"{turniConAvviso} turni con avviso";
                var tipoTitolo = cmd.NuovoTipo == TipoContratto.AChiamata
                    ? "ora è a chiamata"
                    : $"ora è a contratto ({cmd.OreSettimanali} h)";
                avviso = AvvisiService.Prepara(new CreaAvvisoCommand
                {
                    CapogruppoId = team.CapogruppoId.Value,
                    Tipo = TipoAvvisoInformativo.CambioContratto,
                    Titolo = $"{d.Utente.NomeCompleto} {tipoTitolo}: {descrizione}",
                    Dettaglio = $"Dal {cmd.Oggi:dd/MM/yyyy} · prima: " +
                        (contrattoPrecedente == TipoContratto.AContratto
                            ? $"a contratto, {orePrecedenti} h."
                            : "a chiamata."),
                    Mittente = cmd.Mittente,
                    Link = "/Capogruppo",
                    Data = cmd.Istante
                });
                _dbContext.Avvisi.Add(avviso);
            }

            if (team != null)
                team.Versione = Guid.NewGuid();

            var snapshot = new CambioContrattoSnapshotDTO
            {
                DipendenteId = d.Id,
                ContrattoPrecedente = contrattoPrecedente,
                OrePrecedenti = orePrecedenti,
                TipoPrecedente = tipoPrecedente,
                OreSettimanaliPrecedenti = oreSettimanaliPrecedenti,
                DataCambioPrecedente = dataCambioPrecedente,
                StraordinariPregressi = pregressiPrecedenti,
                AnnoStraordinariPregressi = annoPregressiPrecedente,
                DisponibilitaCancellata = disponibilitaCancellata,
                IdNotifica = notifica.Id,
                IdAvviso = avviso?.Id
            };
            await _dbContext.SaveChangesAsync();
            TeamMutationGate.Shared.RegistraAnagrafica(d.Id);

            var versione = CalcolaVersioneCorrente(d, team);
            return new CambiaContrattoDTO
            {
                Nome = d.Utente.NomeCompleto,
                NuovoTipo = d.TipoContratto,
                OreSettimanali = d.OreSettimanali,
                TurniConAvviso = anteprima.TurniConAvviso.Count,
                Versione = versione,
                Snapshot = JsonSerializer.Serialize(snapshot)
            };
        }

        public async Task<CambiaContrattoDTO> Handle(AnnullaCambioContrattoCommand cmd)
        {
            using var accesso = await TeamMutationGate.Shared.EntraAsync();
            CambioContrattoSnapshotDTO snapshot;
            try
            {
                snapshot = JsonSerializer.Deserialize<CambioContrattoSnapshotDTO>(cmd.Snapshot);
                using var documento = JsonDocument.Parse(cmd.Snapshot);
                var radice = documento.RootElement;
                if (!radice.TryGetProperty("DipendenteId", out _) ||
                    !radice.TryGetProperty("ContrattoPrecedente", out _) ||
                    !radice.TryGetProperty("OrePrecedenti", out _) ||
                    !radice.TryGetProperty("StraordinariPregressi", out _) ||
                    !radice.TryGetProperty("AnnoStraordinariPregressi", out _) ||
                    !radice.TryGetProperty("DisponibilitaCancellata", out _) ||
                    !radice.TryGetProperty("IdNotifica", out _) ||
                    !radice.TryGetProperty("IdAvviso", out _))
                    throw new JsonException("Lo snapshot non contiene tutti i dati del cambio.");
            }
            catch (JsonException)
            {
                throw new OperazioneNonConsentitaException("Il cambio di contratto non può più essere annullato.");
            }
            if (snapshot == null || snapshot.DipendenteId != cmd.DipendenteId
                || !Enum.IsDefined(snapshot.ContrattoPrecedente))
                throw new OperazioneNonConsentitaException("Il cambio di contratto non può più essere annullato.");

            var d = await _dbContext.Dipendenti
                .Include(x => x.Utente).Include(x => x.Team)
                .SingleOrDefaultAsync(x => x.Id == cmd.DipendenteId);
            if (d == null)
                throw new OperazioneNonConsentitaException("Il cambio di contratto non può più essere annullato.");
            var team = d.Team?.DataArchiviazione == null ? d.Team : null;
            var versione = CalcolaVersioneCorrente(d, team);
            if (cmd.Versione != versione)
                throw new OperazioneNonConsentitaException("Il cambio di contratto non può più essere annullato.");

            // La data da cancellare è quella del cambio che si annulla, non quella precedente già ripristinata.
            var dataDelCambio = d.DataCambioContratto;
            d.TipoContratto = snapshot.ContrattoPrecedente;
            d.OreSettimanali = snapshot.OrePrecedenti;
            d.TipoContrattoPrecedente = snapshot.TipoPrecedente;
            d.OreSettimanaliPrecedenti = snapshot.OreSettimanaliPrecedenti;
            d.DataCambioContratto = snapshot.DataCambioPrecedente;
            d.StraordinariPregressi = snapshot.StraordinariPregressi;
            d.AnnoStraordinariPregressi = snapshot.AnnoStraordinariPregressi;

            foreach (var riga in snapshot.DisponibilitaCancellata)
            {
                var esistente = await _dbContext.DisponibilitaGiorni
                    .SingleOrDefaultAsync(r => r.DipendenteId == d.Id && r.Data == riga.Data);
                if (esistente == null)
                    _dbContext.DisponibilitaGiorni.Add(new DisponibilitaGiorno
                    {
                        DipendenteId = d.Id,
                        Data = riga.Data,
                        Disponibile = riga.Disponibile
                    });
            }

            if (d.TipoContratto == TipoContratto.AContratto && dataDelCambio.HasValue)
            {
                var future = await _dbContext.DisponibilitaGiorni
                    .Where(r => r.DipendenteId == d.Id && r.Data >= dataDelCambio.Value)
                    .ToListAsync();
                _dbContext.DisponibilitaGiorni.RemoveRange(future);
            }

            if (snapshot.IdNotifica.HasValue)
            {
                var notifica = await _dbContext.Notifiche.FindAsync(snapshot.IdNotifica.Value);
                if (notifica != null)
                    _dbContext.Notifiche.Remove(notifica);
            }
            if (snapshot.IdAvviso.HasValue)
            {
                var avviso = await _dbContext.Avvisi.FindAsync(snapshot.IdAvviso.Value);
                if (avviso != null)
                    _dbContext.Avvisi.Remove(avviso);
            }
            if (team != null)
                team.Versione = Guid.NewGuid();

            await _dbContext.SaveChangesAsync();
            TeamMutationGate.Shared.RegistraAnagrafica(d.Id);
            return new CambiaContrattoDTO
            {
                Nome = d.Utente.NomeCompleto,
                NuovoTipo = d.TipoContratto,
                OreSettimanali = d.OreSettimanali,
                TurniConAvviso = 0,
                Versione = CalcolaVersioneCorrente(d, team),
                Snapshot = cmd.Snapshot
            };
        }

        private string CalcolaVersioneAnteprima(Dipendente d, Team team, AnteprimaCambioContrattoDTO anteprima)
        {
            var payload = new
            {
                d.Id,
                d.Utente.NomeCompleto,
                d.TipoContratto,
                d.OreSettimanali,
                d.TipoContrattoPrecedente,
                d.OreSettimanaliPrecedenti,
                d.DataCambioContratto,
                d.TeamId,
                Team = team == null ? null : new
                {
                    team.Id,
                    team.Versione,
                    team.CapogruppoId,
                    team.Nome
                },
                TurniFuturi = anteprima.TurniFuturi,
                DisponibilitaDaCancellare = anteprima.DisponibilitaDaCancellare,
                TeamCapogruppoBloccante = anteprima.TeamCapogruppoBloccante,
                TurniConAvviso = anteprima.TurniConAvviso
                    .Select(t => new { t.Data, t.Slot })
            };
            return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));
        }

        private string CalcolaVersioneCorrente(Dipendente d, Team team)
        {
            var payload = new
            {
                Dati = LeggiDati(d).Versione,
                d.TeamId,
                d.TipoContratto,
                d.OreSettimanali,
                d.TipoContrattoPrecedente,
                d.OreSettimanaliPrecedenti,
                d.DataCambioContratto,
                d.StraordinariPregressi,
                d.AnnoStraordinariPregressi,
                Appartenenza = TeamMutationGate.Shared.VersioneAppartenenza(d.Id),
                Team = team == null ? null : new { team.Id, team.Versione, team.CapogruppoId, team.Nome }
            };
            return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));
        }
    }
}
