using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Services.Anagrafica
{
    public record AnteprimaCambioContrattoQuery(Guid DipendenteId, DateOnly Oggi, DateTimeOffset Istante);

    public record AnteprimaCambioContrattoDTO(Guid Id, string Nome, TipoContratto TipoAttuale, int? OreAttuali,
        TipoContratto NuovoTipo, string TeamCapogruppoBloccante, int TurniFuturi,
        IReadOnlyList<TurnoConAvvisoDTO> TurniConAvviso, int DisponibilitaDaCancellare, string Versione);

    public record CambiaContrattoCommand(Guid DipendenteId, TipoContratto NuovoTipo, int? OreSettimanali,
        string Versione, DateOnly Oggi, DateTimeOffset Istante, string Mittente);

    public record CambiaContrattoDTO(string Nome, TipoContratto NuovoTipo, int? OreSettimanali,
        int TurniConAvviso, string Versione, string Snapshot);

    public record AnnullaCambioContrattoCommand(Guid DipendenteId, string Snapshot, string Versione,
        DateOnly Oggi, DateTimeOffset Istante);

    public record RigaDisponibilitaCambioSnapshot(DateOnly Data, bool Disponibile);

    public record CambioContrattoSnapshotDTO(Guid DipendenteId, TipoContratto ContrattoPrecedente,
        int? OrePrecedenti, TipoContratto? TipoPrecedente, int? OreSettimanaliPrecedenti,
        DateOnly? DataCambioPrecedente, int StraordinariPregressi, int? AnnoStraordinariPregressi,
        IReadOnlyList<RigaDisponibilitaCambioSnapshot> DisponibilitaCancellata,
        Guid? IdNotifica, Guid? IdAvviso);

    public partial class AnagraficaService
    {
        public async Task<AnteprimaCambioContrattoDTO> Query(AnteprimaCambioContrattoQuery qry)
        {
            using var accesso = await _gate.EntraAsync();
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
            var contrattoIpotetico = new DatiContratto(nuovoTipo,
                nuovoTipo == TipoContratto.AContratto ? 36 : null);
            var turniAnteprima = await _validazione.Query(new AvvisiTurniFuturiQuery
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
            var anteprima = new AnteprimaCambioContrattoDTO(d.Id, d.Utente.NomeCompleto, d.TipoContratto,
                d.OreSettimanali, nuovoTipo, bloccante, turniFuturi, turniAnteprima,
                disponibilitaDaCancellare, null);
            var versione = CalcolaVersioneAnteprima(d, team, anteprima);
            return anteprima with { Versione = versione };
        }

        public async Task<CambiaContrattoDTO> Handle(CambiaContrattoCommand cmd)
        {
            using var accesso = await _gate.EntraAsync();
            var d = await _dbContext.Dipendenti
                .Include(x => x.Utente)
                .Include(x => x.Team)
                .SingleOrDefaultAsync(x => x.Id == cmd.DipendenteId);
            if (d == null)
                throw new InvalidOperationException("Il dipendente non esiste.");
            if (!Enum.IsDefined(cmd.NuovoTipo))
                throw new InvalidOperationException("Il tipo di contratto non è definito.");
            if (cmd.NuovoTipo == d.TipoContratto)
            {
                var gia = d.TipoContratto == TipoContratto.AContratto
                    ? "Il lavoratore è già a contratto."
                    : "Il lavoratore è già a chiamata.";
                throw new InvalidOperationException(gia);
            }
            if (cmd.NuovoTipo == TipoContratto.AContratto && cmd.OreSettimanali is not (36 or 38))
                throw new InvalidOperationException("Seleziona 36 o 38 ore settimanali.");

            var team = d.Team?.DataArchiviazione == null ? d.Team : null;
            if (team != null && team.CapogruppoId == d.Id && cmd.NuovoTipo == TipoContratto.AChiamata)
                throw new InvalidOperationException(
                    $"Per passare {d.Utente.NomeCompleto} a chiamata scegli prima un nuovo capogruppo del {team.Nome}.");

            var contrattoIpotetico = new DatiContratto(cmd.NuovoTipo,
                cmd.NuovoTipo == TipoContratto.AContratto ? cmd.OreSettimanali : null);
            var turniAnteprima = await _validazione.Query(new AvvisiTurniFuturiQuery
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
            var anteprima = new AnteprimaCambioContrattoDTO(d.Id, d.Utente.NomeCompleto, d.TipoContratto,
                d.OreSettimanali, cmd.NuovoTipo,
                team != null && team.CapogruppoId == d.Id && cmd.NuovoTipo == TipoContratto.AChiamata
                    ? team.Nome
                    : null,
                turniFuturi, turniAnteprima, disponibilitaDaCancellare, null);
            anteprima = anteprima with { Versione = CalcolaVersioneAnteprima(d, team, anteprima) };
            if (cmd.Versione != anteprima.Versione)
                throw new InvalidOperationException("Le conseguenze sono cambiate. Verifica di nuovo i dati prima di confermare.");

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
                .Select(r => new RigaDisponibilitaCambioSnapshot(r.Data, r.Disponibile))
                .ToList();

            if (d.TipoContratto == TipoContratto.AContratto)
            {
                d.StraordinariPregressi = await _validazione.Query(new StraordinariPrimaDiQuery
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

            var snapshot = new CambioContrattoSnapshotDTO(d.Id, contrattoPrecedente, orePrecedenti,
                tipoPrecedente, oreSettimanaliPrecedenti, dataCambioPrecedente,
                pregressiPrecedenti, annoPregressiPrecedente, disponibilitaCancellata,
                notifica.Id, avviso?.Id);
            await _dbContext.SaveChangesAsync();
            _gate.RegistraAnagrafica(d.Id);

            var versione = CalcolaVersioneCorrente(d, team);
            return new(d.Utente.NomeCompleto, d.TipoContratto, d.OreSettimanali,
                anteprima.TurniConAvviso.Count, versione,
                JsonSerializer.Serialize(snapshot));
        }

        public async Task<CambiaContrattoDTO> Handle(AnnullaCambioContrattoCommand cmd)
        {
            using var accesso = await _gate.EntraAsync();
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
                throw new InvalidOperationException("Il cambio di contratto non può più essere annullato.");
            }
            if (snapshot == null || snapshot.DipendenteId != cmd.DipendenteId
                || !Enum.IsDefined(snapshot.ContrattoPrecedente))
                throw new InvalidOperationException("Il cambio di contratto non può più essere annullato.");

            var d = await _dbContext.Dipendenti
                .Include(x => x.Utente).Include(x => x.Team)
                .SingleOrDefaultAsync(x => x.Id == cmd.DipendenteId);
            if (d == null)
                throw new InvalidOperationException("Il cambio di contratto non può più essere annullato.");
            var team = d.Team?.DataArchiviazione == null ? d.Team : null;
            var versione = CalcolaVersioneCorrente(d, team);
            if (cmd.Versione != versione)
                throw new InvalidOperationException("Il cambio di contratto non può più essere annullato.");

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
            _gate.RegistraAnagrafica(d.Id);
            return new(d.Utente.NomeCompleto, d.TipoContratto, d.OreSettimanali,
                0, CalcolaVersioneCorrente(d, team), cmd.Snapshot);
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
                Appartenenza = _gate.VersioneAppartenenza(d.Id),
                Team = team == null ? null : new { team.Id, team.Versione, team.CapogruppoId, team.Nome }
            };
            return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));
        }
    }
}
