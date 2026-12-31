using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.WebUtilities;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Avvisi;
using PortPlanner.Web.Areas.Capogruppo.Avvisi;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Web.SignalR.Hubs.Events;
using AvvisiIndexViewModel = PortPlanner.Web.Areas.Capogruppo.Avvisi.IndexViewModel;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace PortPlanner.Web.Areas.Capogruppo
{
    public partial class AvvisiController : CapogruppoBaseController
    {
        private readonly AvvisiService _avvisi;

        public AvvisiController(AvvisiService avvisi)
        {
            _avvisi = avvisi;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Conteggio()
        {
            if (Identita.DipendenteId is not { } capogruppoId)
                return Forbid();

            return Json(new { nonLetti = await _avvisi.Query(new ContaAvvisiNonLettiQuery { CapogruppoId = capogruppoId }) });
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(AvvisiIndexViewModel model)
        {
            if (Identita.DipendenteId is not { } capogruppoId)
                return Forbid();

            var avvisi = await _avvisi.Query(model.ToAvvisiQuery(capogruppoId));
            model.SetAvvisi(avvisi, Orologio.Oggi, LeggiBarcaId);
            return View(model);
        }

        [HttpPost]
        public virtual async Task<IActionResult> Apri(Guid id)
        {
            if (Identita.DipendenteId is not { } capogruppoId)
                return Forbid();

            PulisciSnapshot();
            var avviso = (await _avvisi.Query(new AvvisiQuery { CapogruppoId = capogruppoId }))
                .SingleOrDefault(elemento => elemento.Id == id);
            if (avviso == null)
                return NotFound();

            try
            {
                await _avvisi.Handle(new SegnaAvvisoLettoCommand
                {
                    AvvisoId = id,
                    CapogruppoId = capogruppoId
                });
            }
            catch (OperazioneNonConsentitaException)
            {
                return NotFound();
            }

            await Pubblica(new AvvisiCambiatiEvent());
            var barcaId = LeggiBarcaId(avviso.Link);
            if (barcaId == null)
                return RedirectToAction(MVC.Capogruppo.Home.Index());

            return RedirectToAction(MVC.Capogruppo.GestioneBarca.Index(barcaId.Value, null, null));
        }

        [HttpPost]
        public virtual async Task<IActionResult> SegnaTutteLette()
        {
            if (Identita.DipendenteId is not { } capogruppoId)
                return Forbid();

            PulisciSnapshot();
            var marcate = await _avvisi.Handle(new SegnaTuttiAvvisiLettiCommand { CapogruppoId = capogruppoId });
            await Pubblica(new AvvisiCambiatiEvent());
            if (marcate.Count > 0)
            {
                TempData[SnapshotAvvisiLetteTempDataKey] = JsonSerializer.Serialize(new RipristinaAvvisiSnapshot
                {
                    CapogruppoId = capogruppoId,
                    AvvisoIds = marcate
                });
                Alerts.AddSuccess(this, "Avvisi segnati come letti", 4000);
            }

            return RedirectToAction(Actions.Index());
        }

        [HttpPost]
        public virtual async Task<IActionResult> AnnullaSegnaTutteLette()
        {
            if (Identita.DipendenteId is not { } capogruppoId)
                return Forbid();

            var json = TempData[SnapshotAvvisiLetteTempDataKey] as string;
            TempData.Remove(SnapshotAvvisiLetteTempDataKey);
            var snapshot = string.IsNullOrEmpty(json)
                ? null
                : JsonSerializer.Deserialize<RipristinaAvvisiSnapshot>(json);
            if (snapshot == null || snapshot.CapogruppoId != capogruppoId)
            {
                Alerts.AddError(this, "L'annullamento non è più disponibile.", 6000);
                return RedirectToAction(Actions.Index());
            }

            try
            {
                await _avvisi.Handle(new RipristinaAvvisiNonLettiCommand
                {
                    CapogruppoId = capogruppoId,
                    AvvisoIds = snapshot.AvvisoIds
                });
            }
            catch (OperazioneNonConsentitaException)
            {
                Alerts.AddError(this, "L'annullamento non è più disponibile.", 6000);
                return RedirectToAction(Actions.Index());
            }

            await Pubblica(new AvvisiCambiatiEvent());
            Alerts.AddSuccess(this, "Avvisi ripristinati come non letti.", 4000);
            return RedirectToAction(Actions.Index());
        }

        private void PulisciSnapshot() => TempData.Remove(SnapshotAvvisiLetteTempDataKey);

        private static Guid? LeggiBarcaId(string link)
        {
            const string percorso = "/Capogruppo/GestioneBarca";
            if (string.IsNullOrWhiteSpace(link)
                || !link.StartsWith(percorso + "?", StringComparison.Ordinal))
                return null;

            var query = QueryHelpers.ParseQuery(link[link.IndexOf('?')..]);
            return query.TryGetValue("barcaId", out var valori)
                && valori.Count == 1
                && Guid.TryParse(valori[0], out var barcaId)
                && barcaId != Guid.Empty
                    ? barcaId
                    : null;
        }
    }
}
