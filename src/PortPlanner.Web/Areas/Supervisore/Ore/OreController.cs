using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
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
        public virtual async Task<IActionResult> Index(string ricerca, DateOnly? settimana,
            bool viciniAlLimite, TipoContratto? tipoContratto, int pagina = 1, Guid? lavoratore = null)
        {
            var istante = Orologio.Adesso;
            var oggi = Orologio.OggiAl(istante);
            var dataSelezionata = settimana ?? oggi;
            if (ModelState.GetFieldValidationState(nameof(settimana)) == ModelValidationState.Invalid ||
                dataSelezionata > OreIndexViewModel.UltimaDomenica)
                return BadRequest("Seleziona una data che appartiene a una settimana completa.");

            var lunedi = dataSelezionata.InizioSettimana();
            var domenica = lunedi.AddDays(6);
            var dataRiferimento = oggi >= lunedi && oggi <= domenica ? oggi : lunedi;
            var ids = viciniAlLimite ? await _validazione.Query(new ViciniAlLimiteStraordinariQuery
            {
                Anno = dataRiferimento.Year
            }) : null;
            var elenco = await _anagrafica.Query(new ElencoDipendentiQuery
            {
                Ricerca = ricerca, TipoContratto = tipoContratto, DipendenteIds = ids, Pagina = pagina, Oggi = oggi
            });
            var assenze = await _assenze.Query(new AssenzeDelPeriodoQuery { Dal = lunedi, Al = domenica });
            var righe = new List<RigaOreViewModel>();
            foreach (var persona in elenco.Dipendenti)
            {
                var ore = await _validazione.Query(new RiepilogoOreQuery
                {
                    DipendenteId = persona.Id, Data = dataRiferimento, Istante = istante
                });
                righe.Add(new RigaOreViewModel { Persona = persona, Ore = ore });
            }
            var modello = new OreIndexViewModel
            {
                Ricerca = ricerca,
                TipoContratto = tipoContratto,
                ViciniAlLimite = viciniAlLimite,
                Lunedi = lunedi,
                Domenica = domenica,
                DataRiferimento = dataRiferimento,
                Pagina = elenco.Pagina,
                NumeroPagine = elenco.NumeroPagine,
                Totale = elenco.TotaleElementi,
                Righe = righe,
                Assenze = assenze
            };
            if (!lavoratore.HasValue)
                return View(modello);

            var dettaglio = await _anagrafica.Query(new DettaglioDipendenteQuery
            {
                DipendenteId = lavoratore.Value,
                Oggi = oggi
            });
            if (dettaglio == null)
                return NotFound();

            var riepilogo = await _validazione.Query(new RiepilogoOreQuery
            {
                DipendenteId = dettaglio.Id, Data = dataRiferimento, Istante = istante, IncludiSettimaneDelMese = true
            });
            var inizioAnno = new DateOnly(dataRiferimento.Year, 1, 1);
            var fineAnno = new DateOnly(dataRiferimento.Year, 12, 31);
            var turni = await _turni.Query(new TurniRiepilogoOreQuery
            {
                DipendenteId = dettaglio.Id,
                Dal = lunedi < inizioAnno ? lunedi : inizioAnno,
                Al = domenica > fineAnno ? domenica : fineAnno,
                Istante = istante
            });
            modello.Riepilogo = new RiepilogoIndividualeOreViewModel
            {
                NomeCompleto = dettaglio.NomeCompleto,
                Contratto = dettaglio.TipoContratto,
                Lunedi = lunedi,
                Domenica = domenica,
                DataRiferimento = dataRiferimento,
                Ore = riepilogo,
                Turni = turni
            };
            return View(modello);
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
        public virtual Task<IActionResult> SegnaNonSvolto([FromBody] NonSvoltoRichiesta richiesta) =>
            Esegui(async () =>
            {
                var esito = await _pianificazione.Handle(new SegnaNonSvoltoCommand
                {
                    AssegnazionePersonaId = richiesta.AssegnazionePersonaId, Istante = Orologio.Adesso
                });
                await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
                return esito;
            });

        [HttpPost]
        public virtual Task<IActionResult> AnnullaNonSvolto([FromBody] NonSvoltoRichiesta richiesta) =>
            Esegui(async () =>
            {
                var esito = await _pianificazione.Handle(new AnnullaNonSvoltoCommand
                {
                    AssegnazionePersonaId = richiesta.AssegnazionePersonaId, Istante = Orologio.Adesso,
                    NotificaIds = richiesta.NotificaIds ?? new List<Guid>()
                });
                await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
                return esito;
            });

        private static readonly CultureInfo Italiano = CultureInfo.GetCultureInfo("it-IT");
    }

    // Quello che il browser manda per segnare un turno come non svolto o per annullare: l'ora la decide il server.
    public class NonSvoltoRichiesta
    {
        public Guid AssegnazionePersonaId { get; set; }
        public List<Guid> NotificaIds { get; set; }
    }
}
