using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PortPlanner.Infrastructure;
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
            var model = new TeamIndexViewModel();
            var teams = await _teamService.Query(model.ToElencoTeamQuery(giorno, istante));
            var personeSenzaTeam = await _teamService.Query(model.ToPersoneSenzaTeamQuery());
            var candidati = await _teamService.Query(model.ToDatiMembriTeamQuery(giorno, istante));
            model.SetTeams(teams, personeSenzaTeam, candidati, teamId);
            model.ToastAnnullabile = TempData["TeamUndoToastMessage"] as string;
            model.TokenAnnullamento = TempData["TeamUndoToken"] as string;
            model.DurataResiduaToken = _undoStore.MillisecondiRimanenti(model.TokenAnnullamento, UtenteId);
            return View(model);
        }

        [HttpPost]
        public virtual async Task<IActionResult> Crea(TeamEditViewModel model)
        {
            var registra = RegistrazioneUndo(out var leggiToken);
            try
            {
                if (!model.CapogruppoId.HasValue)
                    throw new OperazioneNonConsentitaException("Seleziona un capogruppo tra i lavoratori disponibili.");
                var team = await _teamService.Handle(model.ToCreaTeamCommand(), registra);
                await Pubblica(new HomeAggiornataEvent());
                if (!MostraToastAnnullabile($"Team {team.Nome} creato", leggiToken()))
                    Alerts.AddSuccess(this, $"Team {team.Nome} creato", TeamUndoStore.DurataToastMillisecondi);
                return RedirectToAction(Actions.Index(team.Id));
            }
            catch (OperazioneNonConsentitaException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                return RedirectToAction(Actions.Index());
            }
        }

        [HttpPost]
        public virtual async Task<IActionResult> Modifica(TeamEditViewModel model)
        {
            var registra = RegistrazioneUndo(out var leggiToken);
            try
            {
                if (!model.CapogruppoId.HasValue)
                    throw new OperazioneNonConsentitaException("Seleziona il capogruppo tra i membri del team.");
                var team = await _teamService.Handle(model.ToModificaTeamCommand(), registra);
                await Pubblica(new HomeAggiornataEvent());
                if (!MostraToastAnnullabile($"Team {team.Nome} aggiornato", leggiToken()))
                    Alerts.AddSuccess(this, $"Team {team.Nome} aggiornato", TeamUndoStore.DurataToastMillisecondi);
            }
            catch (OperazioneNonConsentitaException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
            }
            return RedirectToAction(Actions.Index(model.Id));
        }

        [HttpPost]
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
            catch (OperazioneNonConsentitaException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
            }
            return RedirectToAction(Actions.Index());
        }

        [HttpPost]
        public virtual async Task<IActionResult> Annulla(string token)
        {
            var supervisoreId = UtenteId;
            TeamUndoLease lease = null;
            try
            {
                var applicato = await _teamService.AnnullaConToken(
                    () => _undoStore.ProvaAcquisisci(token, supervisoreId, out lease) ? lease.Snapshot : null,
                    () => _undoStore.Completa(lease));
                if (!applicato)
                {
                    Alerts.AddError(this, "L’annullamento è scaduto, è già stato usato o non appartiene a questo account.", 6000);
                    return RedirectToAction(Actions.Index());
                }
            }
            catch (OperazioneNonConsentitaException ex)
            {
                _undoStore.Rilascia(lease);
                Alerts.AddError(this, ex.Message, 6000);
                return RedirectToAction(Actions.Index(lease?.Snapshot.TeamId));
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
                    return RedirectToAction(Actions.Index(lease?.Snapshot.TeamId));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Errore prima del salvataggio dell'annullamento per il team {TeamId}.", lease?.Snapshot.TeamId);
                _undoStore.Rilascia(lease);
                Alerts.AddError(this, "L’annullamento si è interrotto prima del salvataggio.", 6000);
                return RedirectToAction(Actions.Index(lease?.Snapshot.TeamId));
            }

            await Pubblica(new HomeAggiornataEvent());
            if (lease?.Snapshot.Tipo == TipoAnnullamentoTeam.Appartenenza)
                await Pubblica(new AvvisiCambiatiEvent());
            Alerts.AddSuccess(this, "Operazione annullata", TeamUndoStore.DurataToastMillisecondi);
            return lease.Snapshot.Tipo == TipoAnnullamentoTeam.Crea
                ? RedirectToAction(Actions.Index())
                : RedirectToAction(Actions.Index(lease?.Snapshot.TeamId));
        }

        [HttpPost]
        public virtual async Task<IActionResult> ModificaAppartenenza(TeamAppartenenzaViewModel model)
        {
            var registra = RegistrazioneUndo(out var leggiToken);
            try
            {
                if (!ModelState.IsValid || (model.DestinazioneId.HasValue && !model.VersioneDestinazione.HasValue)
                    || (model.ProvenienzaId.HasValue && !model.VersioneProvenienza.HasValue)
                    || (!model.ProvenienzaId.HasValue && !model.RuoloSezione.HasValue))
                    throw new OperazioneNonConsentitaException("I dati dell'operazione non sono validi. Ricarica la pagina.");
                var comando = model.ToModificaAppartenenzaTeamCommand(Identita.NomeCompleto, Orologio.Adesso);
                var esito = await _teamService.Handle(comando, registra);
                await Pubblica(new HomeAggiornataEvent());
                await Pubblica(new AvvisiCambiatiEvent());
                if (!MostraToastAnnullabile(esito.Messaggio, leggiToken()))
                    Alerts.AddSuccess(this, esito.Messaggio, TeamUndoStore.DurataToastMillisecondi);
                return RedirectToAction(Actions.Index(esito.TeamSelezionatoId));
            }
            catch (OperazioneNonConsentitaException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                return RedirectToAction(Actions.Index(model.ProvenienzaId ?? model.DestinazioneId));
            }
        }

        private Action<TeamUndoSnapshot> RegistrazioneUndo(out Func<string> leggiToken)
        {
            var supervisoreId = UtenteId;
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
    }
}
