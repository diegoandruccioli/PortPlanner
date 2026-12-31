using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Turni;
using PortPlanner.Web.Areas.Dipendente.Notifiche;
using NotificheViewModel = PortPlanner.Web.Areas.Dipendente.Notifiche.IndexViewModel;
using PortPlanner.Web.Infrastructure;
using JsonSerializer = System.Text.Json.JsonSerializer;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Gestisce l'elenco delle notifiche personali del dipendente.
    public partial class NotificheController : DipendenteBaseController
    {
        private readonly NotificheService _notifiche;
        private readonly TurniService _turni;

        public NotificheController(NotificheService notifiche, TurniService turni)
        {
            _notifiche = notifiche;
            _turni = turni;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Conteggio()
        {
            if (Identita.DipendenteId is not { } dipendenteId)
                return Forbid();

            return Json(new { nonLette = await _notifiche.Query(new ContaNotificheNonLetteQuery { DipendenteId = dipendenteId }) });
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(string filtro = "tutte")
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            return View(await CaricaElenco(filtro));
        }

        [HttpGet]
        public virtual async Task<IActionResult> Elenco(string filtro = "tutte")
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            return PartialView("_Elenco", await CaricaElenco(filtro));
        }

        private async Task<NotificheViewModel> CaricaElenco(string filtro)
        {
            var dipendenteId = Identita.DipendenteId.Value;
            var oggi = Orologio.Oggi;
            filtro = FiltroValido(filtro);
            var soloNonLetti = filtro == "non-letti";
            ViewData["FiltroNotifiche"] = filtro;

            var turni = await _turni.Query(new TurniDipendenteQuery
            {
                DipendenteId = dipendenteId,
                Oggi = oggi,
                Istante = Orologio.Adesso
            });

            var tutte = await _notifiche.Query(new NotificheQuery
            {
                DipendenteId = dipendenteId,
                Turni = turni
            });

            var model = new NotificheViewModel
            {
                NomeCompleto = Identita.NomeCompleto,
                Iniziali = Identita.Iniziali,
                AChiamata = turni.TipoContratto == TipoContratto.AChiamata,
                Oggi = oggi
            };
            model.SetNotifiche(tutte, soloNonLetti);
            return model;
        }

        [HttpPost]
        public virtual async Task<IActionResult> Apri(Guid id)
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var dipendenteId = Identita.DipendenteId.Value;
            PulisciSnapshot();

            var elenco = await _notifiche.Query(new NotificheQuery { DipendenteId = dipendenteId });
            var notifica = elenco.SingleOrDefault(n => n.Id == id);
            if (notifica == null)
                return NotFound();

            try
            {
                await _notifiche.Handle(new SegnaNotificaLettaCommand
                {
                    NotificaId = id,
                    DipendenteId = dipendenteId
                });
            }
            catch (OperazioneNonConsentitaException)
            {
                return NotFound();
            }

            return LocalRedirect(DestinazioneNotifica(notifica));
        }

        [HttpPost]
        public virtual async Task<IActionResult> SegnaTutteLette(string filtro)
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var dipendenteId = Identita.DipendenteId.Value;
            PulisciSnapshot();

            var marcate = await _notifiche.Handle(new SegnaTutteNotificheLetteCommand { DipendenteId = dipendenteId });
            if (marcate.Count > 0)
            {
                TempData[SnapshotNotificheLetteTempDataKey] = JsonSerializer.Serialize(new RipristinaNotificheSnapshot
                {
                    DipendenteId = dipendenteId,
                    NotificaIds = marcate
                });
                Alerts.AddSuccess(this, "Notifiche segnate come lette", 4000);
            }

            return RedirectToAction(Actions.Index(FiltroValido(filtro)));
        }

        [HttpPost]
        public virtual async Task<IActionResult> AnnullaSegnaTutteLette(string filtro)
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var dipendenteId = Identita.DipendenteId.Value;
            TempData.Remove(SnapshotDisponibilitaTempDataKey);
            TempData.Remove(SnapshotPreferenzeTempDataKey);
            var json = TempData[SnapshotNotificheLetteTempDataKey] as string;
            TempData.Remove(SnapshotNotificheLetteTempDataKey);

            var snapshot = string.IsNullOrEmpty(json)
                ? null
                : JsonSerializer.Deserialize<RipristinaNotificheSnapshot>(json);
            if (snapshot == null || snapshot.DipendenteId != dipendenteId)
            {
                Alerts.AddError(this, "L'annullamento non è più disponibile.", 6000);
                return RedirectToAction(Actions.Index(FiltroValido(filtro)));
            }

            try
            {
                await _notifiche.Handle(new RipristinaNotificheNonLetteCommand
                {
                    DipendenteId = dipendenteId,
                    NotificaIds = snapshot.NotificaIds
                });
            }
            catch (OperazioneNonConsentitaException)
            {
                Alerts.AddError(this, "L'annullamento non è più disponibile.", 6000);
                return RedirectToAction(Actions.Index(FiltroValido(filtro)));
            }

            Alerts.AddSuccess(this, "Notifiche ripristinate come non lette.", 4000);
            return RedirectToAction(Actions.Index(FiltroValido(filtro)));
        }

        private static string FiltroValido(string filtro) =>
            filtro is "non-letti" or "tutte" ? filtro : null;

        private void PulisciSnapshot()
        {
            TempData.Remove(SnapshotDisponibilitaTempDataKey);
            TempData.Remove(SnapshotPreferenzeTempDataKey);
            TempData.Remove(SnapshotNotificheLetteTempDataKey);
        }

        private static string DestinazioneNotifica(NotificaDTO notifica)
        {
            if (notifica.Tipo == TipoNotifica.CorrezioneOre)
                return "/Dipendente/Ore";

            if (!string.IsNullOrWhiteSpace(notifica.Link)
                && notifica.Link.StartsWith("/", StringComparison.Ordinal)
                && !notifica.Link.StartsWith("//", StringComparison.Ordinal))
            {
                return notifica.Link;
            }

            return notifica.Tipo switch
            {
                TipoNotifica.DisponibilitaNonInviata => "/Dipendente/Disponibilita",
                TipoNotifica.ContrattoCambiato => "/Dipendente/Profilo",
                TipoNotifica.CambioTeam => "/Dipendente/Profilo",
                TipoNotifica.PatenteInScadenza => "/Dipendente/Profilo",
                _ => "/Dipendente/Turni"
            };
        }
    }
}
