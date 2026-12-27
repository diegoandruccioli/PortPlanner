using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public partial class OreController : SupervisoreBaseController
    {
        private readonly AnagraficaService _anagrafica;
        private readonly ValidazioneService _validazione;
        private readonly AssenzeService _assenze;
        private readonly TurniService _turni;
        private readonly PianificazioneService _pianificazione;

        static OreController()
        {
            ModelUnbinderHelpers.ModelUnbinders.Add(typeof(OreIndexViewModel), new SimplePropertyModelUnbinder());
        }

        public OreController(AnagraficaService anagrafica, ValidazioneService validazione, AssenzeService assenze,
            TurniService turni, PianificazioneService pianificazione)
        {
            _anagrafica = anagrafica;
            _validazione = validazione;
            _assenze = assenze;
            _turni = turni;
            _pianificazione = pianificazione;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(OreIndexViewModel model)
        {
            var istante = Orologio.Adesso;
            var oggi = Orologio.OggiAl(istante);
            var dataSelezionata = oggi;
            if ((!string.IsNullOrWhiteSpace(model.Settimana) &&
                    !DateOnly.TryParse(model.Settimana, CultureInfo.InvariantCulture, out dataSelezionata)) ||
                dataSelezionata > OreIndexViewModel.UltimaDomenica)
                return BadRequest("Seleziona una data che appartiene a una settimana completa.");

            model.SetSettimana(dataSelezionata, oggi);
            var ids = model.ViciniAlLimite ? await _validazione.Query(new ViciniAlLimiteStraordinariQuery
            {
                Anno = model.DataRiferimento.Year
            }) : null;
            var elenco = await _anagrafica.Query(model.ToElencoDipendentiQuery(oggi, ids));
            var assenze = await _assenze.Query(model.ToAssenzeDelPeriodoQuery());
            var righe = new List<RigaOreViewModel>();
            foreach (var persona in elenco.Dipendenti)
            {
                var ore = await _validazione.Query(model.ToRiepilogoOreQuery(persona.Id, istante));
                righe.Add(new RigaOreViewModel { Persona = persona, Ore = ore });
            }
            model.SetElenco(elenco, righe, assenze);
            if (!model.Lavoratore.HasValue)
                return View(model);

            var dettaglio = await _anagrafica.Query(new DettaglioDipendenteQuery
            {
                DipendenteId = model.Lavoratore.Value,
                Oggi = oggi
            });
            if (dettaglio == null)
                return NotFound();

            var riepilogo = await _validazione.Query(model.ToRiepilogoOreQuery(dettaglio.Id, istante, includiSettimaneDelMese: true));
            var turni = await _turni.Query(model.ToTurniRiepilogoOreQuery(dettaglio.Id, istante));
            model.SetRiepilogo(dettaglio, riepilogo, turni);
            return View(model);
        }

        // Conferma 106: l'effetto sulle ore, calcolato dal server, prima di segnare il turno.
        [HttpGet]
        public virtual async Task<IActionResult> AnteprimaNonSvolto(Guid id)
        {
            try
            {
                var a = await _pianificazione.Query(new NonSvoltoAnteprimaQuery
                {
                    AssegnazionePersonaId = id,
                    Istante = Orologio.Adesso
                });
                var giorno = a.Data.ToString("ddd d MMM", Italiano);
                return Json(new
                {
                    nomeDipendente = a.NomeDipendente,
                    turno = $"{char.ToUpper(giorno[0], Italiano)}{giorno[1..]} · Slot {a.Slot.OraInizio()} – {a.Slot.OraFine()} · {a.Barca} · {a.Sito}",
                    oreSettimanaPrima = a.OreSettimanaPrima, oreSettimanaDopo = a.OreSettimanaDopo,
                    oreMesePrima = a.OreMesePrima, oreMeseDopo = a.OreMeseDopo
                });
            }
            catch (OperazioneNonConsentitaException ex)
            {
                return BadRequest(new { errore = ex.Message });
            }
        }

        [HttpPost]
        public virtual Task<IActionResult> SegnaNonSvolto([FromBody] NonSvoltoViewModel model) =>
            Esegui(async () =>
            {
                var esito = await _pianificazione.Handle(model.ToSegnaNonSvoltoCommand(Orologio.Adesso));
                await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
                return esito;
            });

        [HttpPost]
        public virtual Task<IActionResult> AnnullaNonSvolto([FromBody] NonSvoltoViewModel model) =>
            Esegui(async () =>
            {
                var esito = await _pianificazione.Handle(new AnnullaNonSvoltoCommand
                {
                    AssegnazionePersonaId = model.AssegnazionePersonaId, Istante = Orologio.Adesso,
                    NotificaIds = model.NotificaIds ?? new List<Guid>()
                });
                await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
                return esito;
            });

        private static readonly CultureInfo Italiano = CultureInfo.GetCultureInfo("it-IT");
    }
}
