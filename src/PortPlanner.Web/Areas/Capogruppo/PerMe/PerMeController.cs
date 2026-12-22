using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.Turni;
using PortPlanner.Web.Areas.Dipendente.Assenze;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Gestisce la pagina personale desktop del capogruppo.
    public partial class PerMeController : CapogruppoBaseController
    {
        private readonly TurniService _turni;
        private readonly ProfiloService _profilo;
        private readonly DisponibilitaService _disponibilita;
        private readonly AssenzeService _assenze;

        public PerMeController(
            TurniService turni,
            ProfiloService profilo,
            DisponibilitaService disponibilita,
            AssenzeService assenze)
        {
            _turni = turni;
            _profilo = profilo;
            _disponibilita = disponibilita;
            _assenze = assenze;
        }

        [HttpGet("/Capogruppo/Turni")]
        public virtual IActionResult TurniLegacy()
        {
            return RedirectPermanent("/Capogruppo/PerMe#turni");
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(DateOnly? dal = null, DateOnly? al = null, string tipo = null)
        {
            if (Identita.DipendenteId is not { } dipendenteId)
                return Forbid();

            var oggi = Orologio.Oggi;
            var istante = Orologio.Adesso;
            var turni = await _turni.Query(new TurniDipendenteQuery
            {
                DipendenteId = dipendenteId,
                Oggi = oggi,
                Istante = istante
            });
            var profilo = await _profilo.Query(new ProfiloQuery
            {
                DipendenteId = dipendenteId,
                Oggi = oggi,
                Istante = istante
            });
            if (profilo == null)
                return NotFound();

            var tipoValido = Enum.TryParse<TipoAssenza>(tipo, out var tipoParsed) && Enum.IsDefined(tipoParsed);
            var richiesta = new RichiediAssenzaViewModel
            {
                Dal = dal,
                Al = al,
                Tipo = tipoValido ? tipoParsed : null,
                Motivo = TempData["MotivoRichiestaAssenza"] as string ?? string.Empty
            };
            if (!ModelState.IsValid)
            {
                Alerts.AddError(this, "Le date inserite non sono valide.", 6000);
            }
            else if (dal.HasValue && al.HasValue)
            {
                if (al.Value < dal.Value)
                {
                    Alerts.AddError(this, "La data finale dell'assenza non può precedere quella iniziale.", 6000);
                }
                else
                {
                    var turniCoinvolti = await _assenze.Query(new TurniCoinvoltiAssenzaQuery
                    {
                        DipendenteId = dipendenteId,
                        Dal = dal.Value,
                        Al = al.Value
                    });
                    richiesta.TurniCoinvolti = turniCoinvolti.Count;
                }
            }

            var assenze = await _assenze.Query(new AssenzeDipendenteQuery
            {
                DipendenteId = dipendenteId
            });
            var model = IndexViewModel.Crea(turni, profilo, Identita.Iniziali);
            model.Assenze = assenze;
            ViewData["RichiediAssenza"] = richiesta;
            ViewData["RichiediAssenzaAction"] = Url.Action(Actions.RichiediAssenza(null));
            return View(model);
        }

        [HttpPost]
        public virtual async Task<IActionResult> RichiediAssenza(RichiediAssenzaViewModel model)
        {
            if (Identita.DipendenteId is not { } dipendenteId)
                return Forbid();

            if (!ModelState.IsValid || !model.Tipo.HasValue)
            {
                Alerts.AddError(this, "Completa i campi obbligatori della richiesta.", 6000);
                TempData["MotivoRichiestaAssenza"] = model.Motivo;
                return RedirectToAction(Actions.Index(model.Dal, model.Al, model.Tipo?.ToString()));
            }

            try
            {
                await _assenze.Handle(new RichiediAssenzaCommand
                {
                    DipendenteId = dipendenteId,
                    Tipo = model.Tipo.Value,
                    Dal = model.Dal.Value,
                    Al = model.Al.Value,
                    Motivo = model.Motivo,
                    RichiedenteId = UtenteId,
                    Istante = Orologio.Adesso
                });
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                TempData["MotivoRichiestaAssenza"] = model.Motivo;
                return RedirectToAction(Actions.Index(model.Dal, model.Al, model.Tipo?.ToString()));
            }

            Alerts.AddSuccess(this, "Richiesta di assenza inviata.", 4000);
            return Redirect(Url.Action(Actions.Index(null, null, null)) + "#assenze");
        }

        [HttpPost]
        public virtual async Task<IActionResult> SalvaPreferenze(IndexViewModel model)
        {
            if (Identita.DipendenteId is not { } dipendenteId)
                return Forbid();

            if (!ModelState.IsValid)
            {
                Alerts.AddError(this, "Le preferenze inviate non sono valide.", 6000);
                return Redirect(Url.Action(Actions.Index(null, null, null)) + "#profilo");
            }

            try
            {
                await _disponibilita.Handle(new SalvaPreferenzeSlotCommand
                {
                    DipendenteId = dipendenteId,
                    Slot = model.Slot
                });
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                return Redirect(Url.Action(Actions.Index(null, null, null)) + "#profilo");
            }

            Alerts.AddSuccess(this, "Preferenze di slot salvate correttamente", 4000);
            return Redirect(Url.Action(Actions.Index(null, null, null)) + "#profilo");
        }
    }
}
