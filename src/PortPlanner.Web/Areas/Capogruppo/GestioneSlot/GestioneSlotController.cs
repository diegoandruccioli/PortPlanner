using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Infrastructure;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;

namespace PortPlanner.Web.Areas.Capogruppo
{
    // Pagina 2.1 del capogruppo: le persone del proprio team in uno slot.
    public partial class GestioneSlotController : CapogruppoBaseController
    {
        private readonly PianificazioneService _pianificazione;
        private readonly AnnullaSlotStore _annulla;
        private readonly RichiesteService _richieste;

        public GestioneSlotController(PianificazioneService pianificazione, AnnullaSlotStore annulla, RichiesteService richieste)
        {
            _pianificazione = pianificazione;
            _annulla = annulla;
            _richieste = richieste;
        }

        [HttpGet]
        public virtual async Task<IActionResult> Index(Guid barcaId, DateOnly data, Slot? slot, string da, string dal)
        {
            // Il capogruppo è sempre un membro del suo team.
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            var dettaglio = await SlotDelTeam(teamId, barcaId, data, slot);
            if (dettaglio == null)
                return NotFound();

            var model = new GestioneSlotViewModel();

            if (da == Provenienza.GestioneBarca)
            {
                if (dettaglio.Origine != OrigineAssegnazione.Capogruppo || Identita.DipendenteId is not Guid capo ||
                    !await _pianificazione.Query(new VerificaGestoreBarcaQuery
                    {
                        BarcaId = barcaId,
                        TeamId = teamId,
                        CapogruppoId = capo
                    }))
                    return NotFound();

                model.DallaGestioneBarca = true;
            }

            model.SetSlot(dettaglio);
            return View(model);
        }

        // Il pezzo di pagina che riempie il pannello laterale: i membri del proprio team oppure, con altriTeam,
        // chi si può richiedere.
        [HttpGet]
        public virtual async Task<IActionResult> Candidati(Guid barcaId, DateOnly data, Slot? slot, Ruolo ruolo, bool sostituzione, bool altriTeam)
        {
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            var dettaglio = await SlotDelTeam(teamId, barcaId, data, slot);
            if (dettaglio == null)
                return NotFound();

            if (altriTeam)
            {
                var daRichiedere = await _pianificazione.Query(new CandidatiDaRichiedereQuery
                {
                    BarcaId = barcaId,
                    Data = data,
                    Slot = slot.Value,
                    Ruolo = ruolo,
                    TeamRichiedenteId = teamId,
                    Istante = Orologio.Adesso
                });
                if (daRichiedere == null)
                    return NotFound();

                var model = new DaRichiedereViewModel();
                model.SetCandidati(daRichiedere);
                return PartialView("_DaRichiedere", model);
            }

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
        public virtual Task<IActionResult> Aggiungi([FromBody] AggiungiPersonaViewModel model)
        {
            var cmd = model?.ToAggiungiPersonaCommand();
            return EseguiSulMioTeam(cmd, () => _pianificazione.Handle(cmd));
        }

        [HttpPost]
        public virtual Task<IActionResult> Sostituisci([FromBody] SostituisciPersonaViewModel model)
        {
            var cmd = model?.ToSostituisciPersonaCommand();
            return EseguiSulMioTeam(cmd, () => _pianificazione.Handle(cmd));
        }

        [HttpPost]
        public virtual Task<IActionResult> Rimuovi([FromBody] RimuoviPersonaViewModel model)
        {
            var cmd = model?.ToRimuoviPersonaCommand();
            return EseguiSulMioTeam(cmd, () => _pianificazione.Handle(cmd));
        }

        [HttpPost]
        public virtual async Task<IActionResult> Richiedi([FromBody] RichiediDipendenteViewModel model)
        {
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            var cmd = model?.ToRichiediDipendenteCommand();
            if (cmd != null)
            {
                cmd.TeamAttualeId = teamId;
                cmd.RichiedenteId = UtenteId;
            }

            return await Esegui(cmd, async () =>
            {
                var esito = await _pianificazione.Handle(cmd);
                var gettone = _annulla.Registra(UtenteId,
                    new RitiroDaToast { TeamId = teamId, RichiestaId = esito.RichiestaId });

                return new { gettone, esito.CapogruppoDestinatario, esito.TeamDestinatario };
            });
        }

        [HttpPost]
        public virtual async Task<IActionResult> Annulla([FromBody] RichiestaDiAnnullamento richiesta)
        {
            if (Identita.TeamId is not { } teamId)
                return Forbid();

            // Se nel frattempo si è diventati capogruppo di un altro team, non si tocca niente di quello vecchio.
            switch (_annulla.Prendi(richiesta?.Gettone, UtenteId))
            {
                case AnnullaPersonaCommand cmd when cmd.TeamAttualeId == teamId:
                    cmd.SoloDelTeam = teamId;
                    return await Esegui(cmd, () => HandleConNotifiche(() => _pianificazione.Handle(cmd)));
                case RitiroDaToast ritiro when ritiro.TeamId == teamId:
                    return await Ritira(ritiro.RichiestaId);
                default:
                    return BadRequest(new { errore = "Non è più possibile annullare." });
            }
        }

        // L'"Annulla" di una richiesta la ritira.
        private async Task<IActionResult> Ritira(Guid richiestaId)
        {
            try
            {
                await _richieste.Handle(new RitiraRichiestaCommand
                {
                    RichiestaId = richiestaId,
                    RichiedenteId = UtenteId,
                    Istante = Orologio.Adesso
                });
                return Json(new { });
            }
            catch (OperazioneNonConsentitaException ex)
            {
                return BadRequest(new { errore = ex.Message });
            }
        }

        private sealed class RitiroDaToast
        {
            public Guid TeamId { get; set; }
            public Guid RichiestaId { get; set; }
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
                    AvvisiIds = esito.AvvisiIds,
                    NotificaIds = esito.NotificaIds
                });
                await PubblicaNotificheCambiate(esito.NotifichePerDipendente);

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

        private async Task<EsitoPersonaDTO> HandleConNotifiche(Func<Task<EsitoPersonaDTO>> comando)
        {
            var esito = await comando();
            await PubblicaNotificheCambiate(esito.NotifichePerDipendente);
            return esito;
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
