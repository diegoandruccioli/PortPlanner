using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Web.Areas.Dipendente.Assenze;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Gestisce la consultazione dei turni coinvolti e l'invio delle richieste di assenza.
    public partial class AssenzeController : DipendenteBaseController
    {
        private readonly AssenzeService _assenze;
        private readonly ProfiloService _profilo;

        // Crea il controller con il servizio delle assenze.
        public AssenzeController(AssenzeService assenze, ProfiloService profilo)
        {
            _assenze = assenze;
            _profilo = profilo;
        }

        // Mostra il form e, se il periodo è valido, il conteggio dei turni coinvolti.
        [HttpGet]
        public virtual async Task<IActionResult> Richiedi(DateOnly? dal, DateOnly? al, string tipo)
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            var dati = await _profilo.Query(new ProfiloQuery
            {
                DipendenteId = Identita.DipendenteId.Value,
                Oggi = Orologio.Oggi,
                Istante = Orologio.Adesso
            });
            if (dati == null)
                return NotFound();

            var tipoValido = Enum.TryParse<TipoAssenza>(tipo, out var tipoParsed) && Enum.IsDefined(tipoParsed);
            var model = new RichiediAssenzaViewModel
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
                    const string errore = "La data finale dell'assenza non può precedere quella iniziale.";
                    if (ViewData[Alerts.ALERTS_KEY] is not AlertsDto avvisi
                        || !avvisi.List.Any(a => a.Value == errore))
                        Alerts.AddError(this, errore, 6000);
                }
                else
                {
                    var turni = await _assenze.Query(new TurniCoinvoltiAssenzaQuery
                    {
                        DipendenteId = Identita.DipendenteId.Value,
                        Dal = dal.Value,
                        Al = al.Value
                    });
                    model.TurniCoinvolti = turni.Count;
                }
            }

            ImpostaLayout(dati.TipoContratto == TipoContratto.AChiamata);
            return View(model);
        }

        // Registra una richiesta di ferie o permesso per la persona identificata dal cookie.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Richiedi(RichiediAssenzaViewModel model)
        {
            if (Identita.DipendenteId == null)
                return Forbid();

            if (!ModelState.IsValid || !model.Tipo.HasValue)
            {
                Alerts.AddError(this, "Completa i campi obbligatori della richiesta.", 6000);
                TempData["MotivoRichiestaAssenza"] = model.Motivo;
                return RedirectToAction(nameof(Richiedi), new { dal = model.Dal, al = model.Al, tipo = model.Tipo });
            }

            try
            {
                await _assenze.Handle(new RichiediAssenzaCommand
                {
                    DipendenteId = Identita.DipendenteId.Value,
                    Tipo = model.Tipo.Value,
                    Dal = model.Dal.Value,
                    Al = model.Al.Value,
                    Motivo = model.Motivo,
                    RichiedenteId = UtenteCorrenteId(),
                    Istante = Orologio.Adesso
                });
            }
            catch (InvalidOperationException ex)
            {
                Alerts.AddError(this, ex.Message, 6000);
                TempData["MotivoRichiestaAssenza"] = model.Motivo;
                return RedirectToAction(nameof(Richiedi), new { dal = model.Dal, al = model.Al, tipo = model.Tipo });
            }

            Alerts.AddSuccess(this, "Richiesta di assenza inviata.", 4000);
            return RedirectToAction(MVC.Dipendente.Profilo.ActionNames.Index, MVC.Dipendente.Profilo.Name);
        }

        // Prepara i dati condivisi dall'intestazione mobile del dipendente.
        private void ImpostaLayout(bool aChiamata)
        {
            ViewData["Title"] = "Richiedi assenza";
            ViewData["NomeDipendente"] = Identita.NomeCompleto;
            ViewData["InizialiDipendente"] = Identita.Iniziali;
            ViewData["DipendenteAChiamata"] = aChiamata;
        }

        // Recupera dal cookie l'identificativo dell'utente che ha effettuato l'accesso.
        private Guid UtenteCorrenteId() =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }
}
