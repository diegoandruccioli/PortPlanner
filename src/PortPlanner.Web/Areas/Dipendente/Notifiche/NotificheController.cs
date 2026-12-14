using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Turni;
using PortPlanner.Web.Areas.Dipendente.Notifiche;
using NotificheViewModel = PortPlanner.Web.Areas.Dipendente.Notifiche.IndexViewModel;
using PortPlanner.Web.Infrastructure;
using JsonSerializer = System.Text.Json.JsonSerializer;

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

            return Json(new { nonLette = await _notifiche.ContaNonLetti(dipendenteId) });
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

            var tutte = await _notifiche.Query(new NotificheQuery
            {
                DipendenteId = dipendenteId,
                SoloNonLetti = false
            });
            var turni = await _turni.Query(new TurniDipendenteQuery
            {
                DipendenteId = dipendenteId,
                Oggi = oggi,
                Istante = Orologio.Adesso
            });

            var nonLette = tutte.Where(n => !n.Letto).ToList();
            var visibili = soloNonLetti ? nonLette : tutte;

            return new NotificheViewModel
            {
                NomeCompleto = Identita.NomeCompleto,
                Iniziali = Identita.Iniziali,
                AChiamata = turni.TipoContratto == TipoContratto.AChiamata,
                Oggi = oggi,
                SoloNonLetti = soloNonLetti,
                TotaleNonLette = nonLette.Count,
                TotaleTutte = tutte.Count,
                Notifiche = visibili
            };
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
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
                await _notifiche.SegnaComeLetto(id, dipendenteId);
            }
            catch (InvalidOperationException)
            {
                return NotFound();
            }

            return LocalRedirect(DestinazioneNotifica(notifica));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> SegnaTutteLette(string filtro)
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var dipendenteId = Identita.DipendenteId.Value;
            PulisciSnapshot();

            var marcate = await _notifiche.SegnaTuttiComeLetti(dipendenteId);
            if (marcate.Count > 0)
            {
                TempData[SnapshotNotificheLetteTempDataKey] = JsonSerializer.Serialize(new RipristinaNotificheSnapshot
                {
                    DipendenteId = dipendenteId,
                    NotificaIds = marcate
                });
                Alerts.AddSuccess(this, "Notifiche segnate come lette", 4000);
            }

            return RedirectToAction(nameof(Index), new { filtro = FiltroValido(filtro) });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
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
                return RedirectToAction(nameof(Index), new { filtro = FiltroValido(filtro) });
            }

            try
            {
                await _notifiche.RipristinaNonLetti(dipendenteId, snapshot.NotificaIds);
            }
            catch (InvalidOperationException)
            {
                Alerts.AddError(this, "L'annullamento non è più disponibile.", 6000);
                return RedirectToAction(nameof(Index), new { filtro = FiltroValido(filtro) });
            }

            Alerts.AddSuccess(this, "Notifiche ripristinate come non lette.", 4000);
            return RedirectToAction(nameof(Index), new { filtro = FiltroValido(filtro) });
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
