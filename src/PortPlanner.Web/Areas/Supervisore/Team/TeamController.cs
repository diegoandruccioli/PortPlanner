using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class TeamController : SupervisoreBaseController
    {
        private readonly TeamService _teamService;
        private readonly TeamUndoStore _undoStore;

        public TeamController(TeamService teamService, TeamUndoStore undoStore)
        {
            _teamService = teamService;
            _undoStore = undoStore;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid? teamId = null)
        {
            var teams = await _teamService.Query(new ElencoTeamQuery { DataRiferimento = DateOnly.FromDateTime(DateTime.Today) });
            var model = new TeamIndexViewModel
            {
                Teams = teams,
                TeamSelezionatoId = teamId ?? teams.FirstOrDefault()?.Id,
                PersoneSenzaTeam = await _teamService.PersoneSenzaTeam(),
                ToastAnnullabile = TempData["TeamUndoToastMessage"] as string,
                TokenAnnullamento = TempData["TeamUndoToken"] as string
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Crea(string nome, Guid? capogruppoId)
        {
            try
            {
                if (!capogruppoId.HasValue)
                    throw new InvalidOperationException("Seleziona un capogruppo tra i lavoratori disponibili.");
                var comando = new CreaTeamCommand { Nome = nome, CapogruppoId = capogruppoId.Value };
                var team = await _teamService.Handle(comando);
                if (!RegistraToastAnnullabile($"Team {team.Nome} creato", comando.Ripristino))
                    Alerts.AddSuccess(this, $"Team {team.Nome} creato", 5000);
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
                var team = await _teamService.Handle(comando);
                if (!RegistraToastAnnullabile($"Team {team.Nome} aggiornato", comando.Ripristino))
                    Alerts.AddSuccess(this, $"Team {team.Nome} aggiornato", 5000);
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
            try
            {
                var comando = new EliminaTeamCommand { TeamId = teamId, Istante = DateTimeOffset.UtcNow };
                var nome = await _teamService.Handle(comando);
                if (!RegistraToastAnnullabile($"Team {nome} eliminato", comando.Ripristino))
                    Alerts.AddSuccess(this, $"Team {nome} eliminato", 5000);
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
            if (!_undoStore.ProvaAcquisisci(token, supervisoreId, out var lease))
            {
                Alerts.AddError(this, "L’annullamento è scaduto, è già stato usato o non appartiene a questo account.", 6000);
                return RedirectToAction(nameof(Index));
            }

            try
            {
                await _teamService.Handle(new AnnullaOperazioneTeamCommand { Snapshot = lease.Snapshot });
                _undoStore.Completa(lease);
                Alerts.AddSuccess(this, "Operazione annullata", 5000);
                return RedirectToAction(nameof(Index), new { teamId = lease.Snapshot.TeamId });
            }
            catch (InvalidOperationException ex)
            {
                _undoStore.Rilascia(lease);
                Alerts.AddError(this, ex.Message, 6000);
                return RedirectToAction(nameof(Index), new { teamId = lease.Snapshot.TeamId });
            }
            catch (DbUpdateException)
            {
                _undoStore.Rilascia(lease);
                Alerts.AddError(this, "Il ripristino non è riuscito perché i dati sono cambiati. Non è stato applicato alcun ripristino.", 6000);
                return RedirectToAction(nameof(Index), new { teamId = lease.Snapshot.TeamId });
            }
        }

        private bool RegistraToastAnnullabile(string messaggio, TeamUndoSnapshot snapshot)
        {
            try
            {
                if (!_undoStore.ProvaRegistra(IdSupervisoreCorrente(), snapshot, out var token))
                    return false;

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
