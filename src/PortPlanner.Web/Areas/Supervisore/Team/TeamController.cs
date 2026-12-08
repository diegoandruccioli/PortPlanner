using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Security.Claims;
using Microsoft.Extensions.Logging;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.SignalR.Hubs.Events;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class TeamController : SupervisoreBaseController
    {
        private readonly TeamService _teamService;
        private readonly TeamUndoStore _undoStore;

        private readonly ILogger<TeamController> _logger;

        public TeamController(TeamService teamService, TeamUndoStore undoStore, ILogger<TeamController> logger)
        {
            _teamService = teamService;
            _undoStore = undoStore;
            _logger = logger;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid? teamId = null)
        {
            var giorno = Orologio.Oggi;
            var istante = Orologio.Adesso;
            var teams = await _teamService.Query(new ElencoTeamQuery { DataRiferimento = giorno, Istante = istante });
            var model = new TeamIndexViewModel
            {
                Teams = teams,
                TeamSelezionatoId = teams.Any(t => t.Id == teamId) ? teamId : teams.FirstOrDefault()?.Id,
                PersoneSenzaTeam = await _teamService.PersoneSenzaTeam(),
                CandidatiMembri = await _teamService.Query(new DatiMembriTeamQuery(giorno, istante)),
                ToastAnnullabile = TempData["TeamUndoToastMessage"] as string,
                TokenAnnullamento = TempData["TeamUndoToken"] as string
            };
            model.DurataResiduaToken = _undoStore.MillisecondiRimanenti(model.TokenAnnullamento, IdSupervisoreCorrente());
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Crea(string nome, Guid? capogruppoId)
        {
            var registra = RegistrazioneUndo(out var leggiToken);
            try
            {
                if (!capogruppoId.HasValue)
                    throw new InvalidOperationException("Seleziona un capogruppo tra i lavoratori disponibili.");
                var comando = new CreaTeamCommand { Nome = nome, CapogruppoId = capogruppoId.Value };
                var team = await _teamService.Handle(comando, registra);
                await Pubblica(new HomeAggiornataEvent());
                if (!MostraToastAnnullabile($"Team {team.Nome} creato", leggiToken()))
                    Alerts.AddSuccess(this, $"Team {team.Nome} creato", TeamUndoStore.DurataToastMillisecondi);
                return RedirectToAction(nameof(Index), new { teamId = team.Id });
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Modifica(Guid teamId, string nome, Guid? capogruppoId)
        {
            var registra = RegistrazioneUndo(out var leggiToken);
            try
            {
                if (!capogruppoId.HasValue)
                    throw new InvalidOperationException("Seleziona il capogruppo tra i membri del team.");
                var comando = new ModificaTeamCommand
                {
                    TeamId = teamId,
                    Nome = nome,
                    CapogruppoId = capogruppoId.Value
                };
                var team = await _teamService.Handle(comando, registra);
                await Pubblica(new HomeAggiornataEvent());
                if (!MostraToastAnnullabile($"Team {team.Nome} aggiornato", leggiToken()))
                    Alerts.AddSuccess(this, $"Team {team.Nome} aggiornato", TeamUndoStore.DurataToastMillisecondi);
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
            }
            return RedirectToAction(nameof(Index), new { teamId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Elimina(Guid teamId)
        {
            var registra = RegistrazioneUndo(out var leggiToken);
            try
            {
                var comando = new EliminaTeamCommand { TeamId = teamId, Istante = Orologio.Adesso };
                var nome = await _teamService.Handle(comando, registra);
                await Pubblica(new HomeAggiornataEvent());
                if (!MostraToastAnnullabile($"Team {nome} eliminato", leggiToken()))
                    Alerts.AddSuccess(this, $"Team {nome} eliminato", TeamUndoStore.DurataToastMillisecondi);
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Annulla(string token)
        {
            var supervisoreId = IdSupervisoreCorrente();
            TeamUndoLease lease = null;
            try
            {
                var applicato = await _teamService.AnnullaConToken(
                    () => _undoStore.ProvaAcquisisci(token, supervisoreId, out lease) ? lease.Snapshot : null,
                    () => _undoStore.Completa(lease));
                if (!applicato)
                {
                    Alerts.AddError(this, "L’annullamento è scaduto, è già stato usato o non appartiene a questo account.", 6000);
                    return RedirectToAction(nameof(Index));
                }
            }
            catch (ConflittoUndoTeamException ex)
            {
                _undoStore.Rilascia(lease);
                Alerts.AddError(this, ex.Message, 6000);
                return RedirectToAction(nameof(Index), new { teamId = lease?.Snapshot.TeamId });
            }
            catch (ScritturaUndoTeamException ex)
            {
                _logger.LogError(ex, "Errore durante l'annullamento del team {TeamId}. Esito {Esito}.", lease?.Snapshot.TeamId, ex.Esito);
                if (ex.Esito == EsitoErroreUndoTeam.StatoInvariato)
                {
                    _undoStore.Rilascia(lease);
                    Alerts.AddError(this, "Il salvataggio non è riuscito. La verifica ha confermato che i dati sono invariati.", 6000);
                }
                else if (ex.Esito == EsitoErroreUndoTeam.Indeterminato)
                {
                    Alerts.AddError(this, "Non è stato possibile verificare l’esito dell’annullamento. Controlla i dati aggiornati prima di continuare.", 6000);
                }

                if (ex.Esito != EsitoErroreUndoTeam.RipristinoApplicato)
                    return RedirectToAction(nameof(Index), new { teamId = lease?.Snapshot.TeamId });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Errore prima del salvataggio dell'annullamento per il team {TeamId}.", lease?.Snapshot.TeamId);
                _undoStore.Rilascia(lease);
                Alerts.AddError(this, "L’annullamento si è interrotto prima del salvataggio.", 6000);
                return RedirectToAction(nameof(Index), new { teamId = lease?.Snapshot.TeamId });
            }

            await Pubblica(new HomeAggiornataEvent());
            if (lease?.Snapshot.Tipo == TipoAnnullamentoTeam.Appartenenza)
                await Pubblica(new AvvisiCambiatiEvent());
            Alerts.AddSuccess(this, "Operazione annullata", TeamUndoStore.DurataToastMillisecondi);
            return lease.Snapshot.Tipo == TipoAnnullamentoTeam.Crea
                ? RedirectToAction(nameof(Index))
                : RedirectToAction(nameof(Index), new { teamId = lease?.Snapshot.TeamId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> ModificaAppartenenza(Guid dipendenteId, Guid? provenienzaId,
            Guid? destinazioneId, Guid? nuovoCapogruppoId, Ruolo? ruoloSezione,
            Guid? versioneProvenienza, Guid? versioneDestinazione, bool confermata)
        {
            var registra = RegistrazioneUndo(out var leggiToken);
            try
            {
                if (!ModelState.IsValid || (destinazioneId.HasValue && !versioneDestinazione.HasValue)
                    || (provenienzaId.HasValue && !versioneProvenienza.HasValue)
                    || (!provenienzaId.HasValue && !ruoloSezione.HasValue))
                    throw new InvalidOperationException("I dati dell'operazione non sono validi. Ricarica la pagina.");
                var esito = await _teamService.Handle(new ModificaAppartenenzaTeamCommand
                {
                    DipendenteId = dipendenteId, ProvenienzaId = provenienzaId, DestinazioneId = destinazioneId,
                    NuovoCapogruppoId = nuovoCapogruppoId, RuoloSezione = ruoloSezione, Confermata = confermata,
                    VersioneProvenienza = versioneProvenienza, VersioneDestinazione = versioneDestinazione,
                    Mittente = Identita.NomeCompleto, Istante = Orologio.Adesso
                }, registra);
                await Pubblica(new HomeAggiornataEvent());
                await Pubblica(new AvvisiCambiatiEvent());
                if (!MostraToastAnnullabile(esito.Messaggio, leggiToken()))
                    Alerts.AddSuccess(this, esito.Messaggio, TeamUndoStore.DurataToastMillisecondi);
                return RedirectToAction(nameof(Index), new { teamId = esito.TeamSelezionatoId });
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                return RedirectToAction(nameof(Index), new { teamId = provenienzaId ?? destinazioneId });
            }
        }

        private Action<TeamUndoSnapshot> RegistrazioneUndo(out Func<string> leggiToken)
        {
            var supervisoreId = IdSupervisoreCorrente();
            string token = null;
            leggiToken = () => token;
            return snapshot => _undoStore.ProvaRegistra(supervisoreId, snapshot, out token);
        }

        private bool MostraToastAnnullabile(string messaggio, string token)
        {
            if (token == null)
                return false;

            try
            {

                TempData["TeamUndoToastMessage"] = messaggio;
                TempData["TeamUndoToken"] = token;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private Guid IdSupervisoreCorrente() =>
            Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    }
}
