using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Domain;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Pagina 2.1 del capogruppo: le persone del proprio team in uno slot.
    public partial class GestioneSlotController : CapogruppoBaseController
    {
        private readonly PianificazioneService _pianificazione;
        private readonly AnnullaSlotStore _annulla;

        public GestioneSlotController(PianificazioneService pianificazione, AnnullaSlotStore annulla)
        {
            _pianificazione = pianificazione;
            _annulla = annulla;
        }

        private Guid UtenteId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier));

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid barcaId, DateOnly data, Slot? slot)
        {
            // Il capogruppo è sempre un membro del suo team.
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            var dettaglio = await SlotDelTeam(teamId, barcaId, data, slot);
            if (dettaglio == null)
                return NotFound();

            return View(dettaglio);
        }

        // Il pezzo di pagina che riempie il pannello laterale: solo i membri del proprio team.
        [HttpGet]
        public virtual async Task<IActionResult> Candidati(Guid barcaId, DateOnly data, Slot? slot, Ruolo ruolo, bool sostituzione)
        {
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            var dettaglio = await SlotDelTeam(teamId, barcaId, data, slot);
            if (dettaglio == null)
                return NotFound();

            var candidati = await _pianificazione.Query(new CandidatiSlotQuery
            {
                BarcaId = barcaId,
                Data = data,
                Slot = slot.Value,
                Ruolo = ruolo,
                Istante = Orologio.Adesso
            });
            if (candidati == null)
                return NotFound();

            // Chi è di un altro team non deve uscire dal server.
            candidati.AltriTeam = new List<CandidatoDTO>();

            return PartialView("_Candidati", new CandidatiViewModel
            {
                TeamNome = dettaglio.TeamNome,
                Ruolo = ruolo,
                Sostituzione = sostituzione,
                Candidati = candidati
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Aggiungi([FromBody] AggiungiPersonaCommand cmd) =>
            EseguiSulMioTeam(cmd, () => _pianificazione.Handle(cmd));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Sostituisci([FromBody] SostituisciPersonaCommand cmd) =>
            EseguiSulMioTeam(cmd, () => _pianificazione.Handle(cmd));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual Task<IActionResult> Rimuovi([FromBody] RimuoviPersonaCommand cmd) =>
            EseguiSulMioTeam(cmd, () => _pianificazione.Handle(cmd));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Annulla([FromBody] RichiestaDiAnnullamento richiesta)
        {
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            var cmd = _annulla.Prendi(richiesta?.Gettone, UtenteId);
            // Se nel frattempo si è diventati capogruppo di un altro team, non si tocca lo slot di quello vecchio.
            if (cmd == null || cmd.TeamAttualeId != teamId)
                return BadRequest(new { errore = "Non è più possibile annullare." });

            cmd.SoloDelTeam = teamId;
            return await Esegui(cmd, () => _pianificazione.Handle(cmd));
        }

        // Il browser dice barca, giorno, slot e persone; il team è sempre quello di chi è collegato.
        private async Task<IActionResult> EseguiSulMioTeam<TComando>(TComando cmd, Func<Task<EsitoPersonaDTO>> comando)
            where TComando : ComandoPersona
        {
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            if (cmd != null)
            {
                cmd.TeamAttualeId = teamId;
                cmd.SoloDelTeam = teamId;
            }

            return await Esegui(cmd, async () =>
            {
                var esito = await comando();
                var gettone = _annulla.Registra(UtenteId, new AnnullaPersonaCommand
                {
                    BarcaId = cmd.BarcaId,
                    Data = cmd.Data,
                    Slot = cmd.Slot,
                    TeamAttualeId = teamId,
                    Entrato = esito.Entrato,
                    Uscito = esito.Uscito,
                    RichiestaIds = esito.RichiestaIds,
                    AvvisiIds = esito.AvvisiIds
                });

                // Al browser vanno solo i testi per il messaggio e il gettone.
                return new
                {
                    gettone,
                    esito.NomeEntrato,
                    esito.NomeUscito,
                    esito.AnomaliaDiRuolo,
                    esito.Avvisi,
                    esito.CapigruppoAvvisati
                };
            });
        }

        // Il team dello slot, se è quello indicato. Null per tutto il resto, parametri errati compresi.
        private async Task<GestioneSlotDTO> SlotDelTeam(Guid teamId, Guid barcaId, DateOnly data, Slot? slot)
        {
            // Un parametro scritto male o mancante non deve diventare il primo slot.
            if (!ModelState.IsValid || slot == null)
                return null;

            var dettaglio = await _pianificazione.Query(new GestioneSlotQuery
            {
                BarcaId = barcaId,
                Data = data,
                Slot = slot.Value,
                DatiRidottiPerEsterni = true
            });

            return dettaglio == null || dettaglio.TeamId != teamId || dettaglio.TeamArchiviato ? null : dettaglio;
        }
    }

    public class RichiestaDiAnnullamento
    {
        public string Gettone { get; set; }
    }
}
