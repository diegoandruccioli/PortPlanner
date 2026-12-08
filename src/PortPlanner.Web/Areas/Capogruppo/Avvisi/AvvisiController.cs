using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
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

            return Json(new { nonLetti = await _avvisi.ContaNonLetti(capogruppoId) });
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(string filtro = "tutte")
        {
            if (Identita.DipendenteId is not { } capogruppoId)
                return Forbid();

            var tutti = await _avvisi.Query(new AvvisiQuery { CapogruppoId = capogruppoId });
            var nonLetti = tutti.Where(avviso => !avviso.Letto).ToList();
            var soloNonLetti = string.Equals(filtro, "non-letti", StringComparison.OrdinalIgnoreCase);

            return View(new AvvisiIndexViewModel
            {
                Oggi = Orologio.Oggi,
                SoloNonLetti = soloNonLetti,
                TotaleNonLetti = nonLetti.Count,
                TotaleTutti = tutti.Count,
                Avvisi = (soloNonLetti ? nonLetti : tutti)
                    .Select(avviso => new AvvisoCardViewModel
                    {
                        Avviso = avviso,
                        VediBarca = LeggiBarcaId(avviso.Link).HasValue
                    })
                    .ToList()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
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
                await _avvisi.SegnaComeLetto(id, capogruppoId);
            }
            catch (InvalidOperationException)
            {
                return NotFound();
            }

            await Pubblica(new AvvisiCambiatiEvent());
            var barcaId = LeggiBarcaId(avviso.Link);
            if (barcaId == null)
                return LocalRedirect("/Capogruppo");

            var destinazione = Url.Action("Index", "GestioneBarca", new { area = "Capogruppo", barcaId });
            if (string.IsNullOrWhiteSpace(destinazione))
                throw new InvalidOperationException("Non è stato possibile generare il collegamento alla barca.");
            return LocalRedirect(destinazione);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> SegnaTutteLette()
        {
            if (Identita.DipendenteId is not { } capogruppoId)
                return Forbid();

            PulisciSnapshot();
            var marcate = await _avvisi.SegnaTuttiComeLetti(capogruppoId);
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

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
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
                return RedirectToAction(nameof(Index));
            }

            try
            {
                await _avvisi.RipristinaNonLetti(capogruppoId, snapshot.AvvisoIds);
            }
            catch (InvalidOperationException)
            {
                Alerts.AddError(this, "L'annullamento non è più disponibile.", 6000);
                return RedirectToAction(nameof(Index));
            }

            await Pubblica(new AvvisiCambiatiEvent());
            Alerts.AddSuccess(this, "Avvisi ripristinati come non letti.", 4000);
            return RedirectToAction(nameof(Index));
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
