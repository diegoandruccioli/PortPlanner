using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Validazione
{
    // Cosa succede se questa persona lavora in questo slot.
    public class ValutaTurnoQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public required DateTimeOffset Istante { get; set; }
    }

    public class AvvisoContrattualeDTO
    {
        public TipoAvviso Tipo { get; set; }
        public GravitaAvviso Gravita { get; set; }

        // Già pronto da mostrare, con le ore e i turni coinvolti.
        public string Testo { get; set; }
    }

    // La risposta è un oggetto e non una lista nuda, come negli altri servizi: così si può aggiungere
    // qualche campo (per esempio un conteggio) senza cambiare chi la usa.
    public class ValutaTurnoDTO
    {
        public List<AvvisoContrattualeDTO> Avvisi { get; set; }
        public List<AvvisoContrattualeDTO> AvvisiConRichieste { get; set; } = new();

        // Assenza e contratto scaduto o non iniziato: restano a parte perché cambiano l'ordine dei candidati
        // e non entrano nel messaggio di conferma del supervisore.
        public List<AvvisoContrattualeDTO> AvvisiForti { get; set; } = new();
    }

    // Gli avvisi di tutti i turni confermati di un periodo, per le griglie con molti turni.
    public class AvvisiTurniQuery
    {
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
        public Guid? AssegnazioneTeamId { get; set; }
    }

    public class AvvisiTurnoPersonaDTO
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public List<AvvisoContrattualeDTO> Avvisi { get; set; }
    }

    public class ConteggioAvvisiTurniQuery
    {
        public List<Guid> DipendenteIds { get; set; } = new();
        public DateOnly Dal { get; set; }
        public DateOnly FinoEsclusa { get; set; }
        public DateOnly DataRiepilogo { get; set; }
    }

    public class ConteggioAvvisiTurniDTO
    {
        public Guid DipendenteId { get; set; }
        public int NumeroAvvisi { get; set; }
    }

    // Le righe del modal "Vincoli contrattuali" per la settimana che contiene la data.
    public class RiepilogoVincoliQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Data { get; set; }
        public required DateTimeOffset Istante { get; set; }
    }

    public enum StatoVincolo
    {
        NeiLimiti = 0,
        ConAvviso = 1,
        NonApplicabile = 2
    }

    public class RigaVincoloDTO
    {
        public TipoAvviso Tipo { get; set; }
        public StatoVincolo Stato { get; set; }

        // I testi degli avvisi della settimana, vuoto se la riga è nei limiti.
        public List<string> Avvisi { get; set; }

        // Il testo breve a destra della riga: "Nei limiti", "1 avviso", "30 di 36 h confermate".
        public string Valore { get; set; }

        // La spiegazione sotto la riga: i testi degli avvisi, oppure perché la regola è rispettata.
        public string Dettaglio { get; set; }
    }

    public class RiepilogoVincoliDTO
    {
        public DateOnly InizioSettimana { get; set; }
        public DateOnly FineSettimana { get; set; }

        // Per chi è a chiamata ci sono tre righe: un turno al giorno, riposo di 11 ore e disponibilità.
        public List<RigaVincoloDTO> Righe { get; set; }

        public bool AChiamata { get; set; }

        // È il numero del link "N avvisi · Vincoli contrattuali".
        public int RigheConAvviso => Righe.Count(r => r.Stato == StatoVincolo.ConAvviso);
    }

    // Ore e straordinari di una persona nella settimana, nel mese e nell'anno della data.
    public class RiepilogoOreQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Data { get; set; }
        public required DateTimeOffset Istante { get; set; }
        public bool IncludiSettimaneDelMese { get; set; }
    }

    public class SettimanaOreDTO
    {
        public DateOnly Lunedi { get; set; }
        public int Ore { get; set; }
        public int Straordinari { get; set; }
    }

    public class RiepilogoOreDTO
    {
        public bool VicinoAlLimite => LimiteStraordinari is int limite && SuperaSoglia(StraordinariAnno, limite);
        internal static bool SuperaSoglia(int ore, int limite) => ore * 5L > limite * 4L;
        public int? ResiduoStraordinari => LimiteStraordinari is int limite ? Math.Max(0, limite - StraordinariAnno) : null;

        // Ore dei turni assegnati.
        public int OreSettimana { get; set; }

        // Ore della settimana se le richieste in attesa fossero accettate.
        public int OreSettimanaConRichieste { get; set; }

        public int StraordinariSettimana { get; set; }
        public int OreMese { get; set; }
        public int OreAnno { get; set; }

        // Vuoti per chi è a chiamata, che non ha monte ore né straordinari.
        public int? MonteOre { get; set; }
        public int? LimiteStraordinari { get; set; }

        // Comprende il saldo iniziale.
        public int StraordinariAnno { get; set; }

        // Dodici valori, da gennaio, calcolati dai turni: il saldo iniziale non ha un mese.
        public int[] StraordinariPerMese { get; set; }
        public IReadOnlyList<SettimanaOreDTO> SettimaneDelMese { get; set; } = Array.Empty<SettimanaOreDTO>();
    }

    public class StraordinariPrimaDiQuery
    {
        public Guid DipendenteId { get; set; }
        public int Anno { get; set; }
        public DateOnly Prima { get; set; }
    }

    public class TurnoConAvvisoDTO
    {
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public IReadOnlyList<string> Avvisi { get; set; }
    }

    public class AvvisiTurniFuturiQuery
    {
        public Guid DipendenteId { get; set; }
        public DatiContratto Contratto { get; set; }
        public required DateTimeOffset Istante { get; set; }
    }

    public partial class ValidazioneService
    {
        // Gli avvisi causati dal turno indicato, nessuno se il turno va bene. Serve sia per i candidati
        // (la persona non è ancora nello slot) sia per i turni già assegnati (la persona c'è già).
        public Task<ValutaTurnoDTO> Query(ValutaTurnoQuery qry) => ValutaTurno(_dbContext, qry);

        internal static async Task<ValutaTurnoDTO> ValutaTurno(PortPlannerDbContext db, ValutaTurnoQuery qry)
        {
            var contratto = await Contratto(db, qry.DipendenteId);
            var turni = await TurniAssegnati(db, qry.DipendenteId);
            var inAttesa = await TurniInAttesa(db, qry.DipendenteId, qry.Istante);
            var disponibili = (await GiorniDisponibili(db, new List<Guid> { qry.DipendenteId }))
                .GetValueOrDefault(qry.DipendenteId);
            var avvisi = TuttiGliAvvisi(contratto, turni, qry.Data, qry.Slot, disponibili);
            var turniConRichieste = turni
                .Concat(inAttesa)
                .Append((qry.Data, qry.Slot))
                .Distinct()
                .ToList();
            var avvisiConRichieste = TuttiGliAvvisi(contratto, turniConRichieste, qry.Data, qry.Slot, disponibili)
                .Where(avviso => avvisi.Any(confermato =>
                    confermato.Tipo == avviso.Tipo
                    && confermato.Gravita == avviso.Gravita
                    && confermato.Testo == avviso.Testo) == false)
                .Select(avviso => new AvvisoContrattualeDTO
                {
                    Tipo = avviso.Tipo,
                    Gravita = avviso.Gravita,
                    Testo = $"Se accetti la richiesta in attesa: {avviso.Testo}"
                })
                .ToList();

            // Il preavviso conta da adesso: vale solo per l'assegnazione che si sta valutando, e non per le richieste.
            if (RegoleContrattuali.ValutaPreavviso(qry.Data, qry.Slot, qry.Istante) is { } preavviso)
                avvisi.Add(preavviso);

            return new ValutaTurnoDTO
            {
                Avvisi = avvisi,
                AvvisiConRichieste = avvisiConRichieste,
                AvvisiForti = RegoleContrattuali.ValutaValidita(await Validita(db, qry.DipendenteId, qry.Data), qry.Data,
                    turnoAssegnato: false)
            };
        }

        // Valuta gli avvisi di più lavoratori caricando contratti e turni una sola volta per l'elenco.
        public Task<List<ConteggioAvvisiTurniDTO>> Query(ConteggioAvvisiTurniQuery qry) => ConteggioAvvisiTurni(_dbContext, qry);

        internal static async Task<List<ConteggioAvvisiTurniDTO>> ConteggioAvvisiTurni(PortPlannerDbContext db, ConteggioAvvisiTurniQuery qry)
        {
            var ids = qry.DipendenteIds.Distinct().ToList();
            if (ids.Count == 0)
                return new List<ConteggioAvvisiTurniDTO>();

            var contratti = await Contratti(db, ids);
            var turniPerDipendente = await TurniAssegnati(db, ids);
            var disponibili = await GiorniDisponibiliDeiChiamati(db, contratti);

            return ids.Select(id =>
            {
                var contratto = contratti[id];
                var turni = turniPerDipendente.GetValueOrDefault(id) ?? new List<(DateOnly Data, Slot Slot)>();
                var avvisi = turni
                    .Where(t => t.Data >= qry.Dal && t.Data < qry.FinoEsclusa)
                    .SelectMany(t => TuttiGliAvvisi(contratto, turni, t.Data, t.Slot, disponibili.GetValueOrDefault(id)))
                    .Select(a => a.Tipo)
                    .ToHashSet();

                if (turni.Any(t => t.Data >= qry.Dal && t.Data < qry.FinoEsclusa)
                    && AvvisiStraordinariAnnui(contratto, turni, qry.DataRiepilogo).Any())
                    avvisi.Add(TipoAvviso.StraordinariAnnui);

                return new ConteggioAvvisiTurniDTO { DipendenteId = id, NumeroAvvisi = avvisi.Count };
            }).ToList();
        }

        // Solo i turni con almeno un avviso. Contratti e turni si leggono una volta per tutte le persone.
        public Task<List<AvvisiTurnoPersonaDTO>> Query(AvvisiTurniQuery qry) => AvvisiTurni(_dbContext, qry);

        internal static async Task<List<AvvisiTurnoPersonaDTO>> AvvisiTurni(PortPlannerDbContext db, AvvisiTurniQuery qry)
        {
            var persone = db.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.NonSvolto == false
                    && p.AssegnazioneTeam.Data >= qry.Dal && p.AssegnazioneTeam.Data <= qry.Al);
            if (qry.AssegnazioneTeamId is Guid assegnazione)
                persone = persone.Where(p => p.AssegnazioneTeamId == assegnazione);

            var ids = await persone
                .Select(p => p.DipendenteId)
                .Distinct()
                .ToListAsync();

            var contratti = await Contratti(db, ids);
            var turniPerDipendente = await TurniAssegnati(db, ids);
            var disponibili = await GiorniDisponibiliDeiChiamati(db, contratti);
            var validita = await Validita(db, ids, qry.Dal, qry.Al);

            // Gli avvisi forti vengono prima: il turno è già assegnato, quindi un'assenza lo lascia scoperto.
            return turniPerDipendente
                .SelectMany(persona => persona.Value
                    .Where(t => t.Data >= qry.Dal && t.Data <= qry.Al)
                    .Select(t => new AvvisiTurnoPersonaDTO
                    {
                        DipendenteId = persona.Key,
                        Data = t.Data,
                        Slot = t.Slot,
                        Avvisi = RegoleContrattuali.ValutaValidita(validita[persona.Key], t.Data, turnoAssegnato: true)
                            .Concat(TuttiGliAvvisi(contratti[persona.Key], persona.Value, t.Data, t.Slot,
                                disponibili.GetValueOrDefault(persona.Key)))
                            .ToList()
                    }))
                .Where(t => t.Avvisi.Count > 0)
                .ToList();
        }

        public async Task<RiepilogoVincoliDTO> Query(RiepilogoVincoliQuery qry)
        {
            var contratto = await Contratto(_dbContext, qry.DipendenteId);
            var turni = await TurniAssegnati(_dbContext, qry.DipendenteId);
            var disponibili = (await GiorniDisponibili(_dbContext, new List<Guid> { qry.DipendenteId }))
                .GetValueOrDefault(qry.DipendenteId);
            var lunedi = qry.Data.InizioSettimana();
            var domenica = lunedi.FineSettimana();

            var avvisi = turni
                .Where(t => t.Data >= lunedi && t.Data <= domenica)
                .OrderBy(t => t.Data).ThenBy(t => t.Slot)
                .SelectMany(t => TuttiGliAvvisi(contratto, turni, t.Data, t.Slot, disponibili))
                .ToList();

            var aContratto = contratto.Tipo == TipoContratto.AContratto;
            var tipi = aContratto
                ? new[]
                {
                    TipoAvviso.OreSettimanali, TipoAvviso.RiposoGiornaliero, TipoAvviso.TurniConsecutivi,
                    TipoAvviso.RiposoSettimanale, TipoAvviso.LavoroNotturno, TipoAvviso.StraordinariAnnui
                }
                : new[] { TipoAvviso.UnTurnoAlGiorno, TipoAvviso.RiposoGiornaliero, TipoAvviso.DisponibilitaNonDichiarata };

            var righe = tipi.Select(tipo =>
            {
                var testi = avvisi.Where(a => a.Tipo == tipo).Select(a => a.Testo).Distinct().ToList();
                return new RigaVincoloDTO
                {
                    Tipo = tipo,
                    Stato = testi.Count > 0 ? StatoVincolo.ConAvviso : StatoVincolo.NeiLimiti,
                    Avvisi = testi
                };
            }).ToList();

            if (aContratto)
            {
                // Gli straordinari annui si controllano anche se questa settimana non ne produce.
                var rigaStraordinari = righe.Single(r => r.Tipo == TipoAvviso.StraordinariAnnui);
                rigaStraordinari.Avvisi = AvvisiStraordinariAnnui(contratto, turni, qry.Data);
                rigaStraordinari.Stato = rigaStraordinari.Avvisi.Count > 0 ? StatoVincolo.ConAvviso : StatoVincolo.NeiLimiti;

                // Il lavoro notturno riguarda solo chi ha turni 0-6 nelle finestre che toccano la settimana.
                var notturno = turni.Any(t => t.Slot == Slot.Dalle0Alle6
                    && t.Data > lunedi.AddDays(-RegoleContrattuali.GiorniDellaFinestra)
                    && t.Data < domenica.AddDays(RegoleContrattuali.GiorniDellaFinestra));
                if (notturno == false)
                    righe.Single(r => r.Tipo == TipoAvviso.LavoroNotturno).Stato = StatoVincolo.NonApplicabile;
            }

            var inAttesa = await TurniInAttesa(_dbContext, qry.DipendenteId, qry.Istante);
            foreach (var riga in righe)
                Descrivi(riga, contratto, turni, inAttesa, qry.Data, disponibili);

            return new RiepilogoVincoliDTO { InizioSettimana = lunedi, FineSettimana = domenica, Righe = righe, AChiamata = !aContratto };
        }

        public Task<RiepilogoOreDTO> Query(RiepilogoOreQuery qry) => RiepilogoOre(_dbContext, qry);

        internal static async Task<RiepilogoOreDTO> RiepilogoOre(PortPlannerDbContext db, RiepilogoOreQuery qry)
        {
            var contratto = await Contratto(db, qry.DipendenteId);
            var turni = await TurniAssegnati(db, qry.DipendenteId);
            var inAttesa = await TurniInAttesa(db, qry.DipendenteId, qry.Istante);
            var aContratto = contratto.Tipo == TipoContratto.AContratto;

            var perMese = new int[12];
            var straordinari = new List<(DateOnly Data, int Ore)>();
            if (aContratto)
            {
                straordinari = RegoleContrattuali.Straordinari(contratto, turni);
                foreach (var s in straordinari.Where(s => s.Data.Year == qry.Data.Year))
                    perMese[s.Data.Month - 1] += s.Ore;
            }
            bool NelMese(DateOnly data) => data.Year == qry.Data.Year && data.Month == qry.Data.Month;
            var turniMese = turni.Where(t => NelMese(t.Data)).ToList();
            var straordinariSettimane = qry.IncludiSettimaneDelMese
                ? straordinari.Where(s => NelMese(s.Data)).ToLookup(s => s.Data.InizioSettimana())
                : null;

            var inizioSettimana = qry.Data.InizioSettimana();
            var fineSettimana = inizioSettimana.FineSettimana();
            return new RiepilogoOreDTO
            {
                OreSettimana = RegoleContrattuali.OreNellaSettimana(turni, qry.Data),
                OreSettimanaConRichieste = RegoleContrattuali.OreNellaSettimana(turni.Concat(inAttesa), qry.Data),
                StraordinariSettimana = straordinari
                    .Where(s => s.Data >= inizioSettimana && s.Data <= fineSettimana)
                    .Sum(s => s.Ore),
                OreMese = turniMese.Count * SlotExtensions.OreDiUnoSlot,
                OreAnno = turni.Count(t => t.Data.Year == qry.Data.Year) * SlotExtensions.OreDiUnoSlot,
                MonteOre = aContratto ? contratto.OreSettimanali : null,
                LimiteStraordinari = aContratto ? RegoleContrattuali.LimiteStraordinari(contratto.OreSettimanali.Value) : null,
                StraordinariAnno = RegoleContrattuali.StraordinariNellAnno(contratto, turni, qry.Data.Year),
                StraordinariPerMese = perMese,
                SettimaneDelMese = qry.IncludiSettimaneDelMese
                    ? turniMese.GroupBy(t => t.Data.InizioSettimana()).OrderBy(g => g.Key)
                        .Select(g => new SettimanaOreDTO
                        {
                            Lunedi = g.Key,
                            Ore = RegoleContrattuali.OreNellaSettimana(g, g.Key),
                            Straordinari = straordinariSettimane[g.Key].Sum(s => s.Ore)
                        }).ToArray()
                    : Array.Empty<SettimanaOreDTO>()
            };
        }

        // Restituisce il totale annuo registrato dal contratto prima della data indicata.
        public Task<int> Query(StraordinariPrimaDiQuery qry) => StraordinariPrimaDi(_dbContext, qry);

        internal static async Task<int> StraordinariPrimaDi(PortPlannerDbContext db, StraordinariPrimaDiQuery qry)
        {
            var contratto = await Contratto(db, qry.DipendenteId);
            var turni = await TurniAssegnati(db, qry.DipendenteId);
            var precedenti = turni.Where(t => t.Data < qry.Prima).ToList();
            // Il periodo salvato impedisce di ricalcolare anche i turni del contratto precedente.
            return RegoleContrattuali.StraordinariNellAnno(contratto, precedenti, qry.Anno);
        }

        // Elenca i soli turni futuri con almeno un avviso rispetto al contratto ipotetico.
        public Task<List<TurnoConAvvisoDTO>> Query(AvvisiTurniFuturiQuery qry) => AvvisiTurniFuturi(_dbContext, qry);

        internal static async Task<List<TurnoConAvvisoDTO>> AvvisiTurniFuturi(PortPlannerDbContext db, AvvisiTurniFuturiQuery qry)
        {
            var turni = await db.AssegnazioniPersone.AsNoTracking()
                .Where(p => p.DipendenteId == qry.DipendenteId && p.NonSvolto == false)
                .Select(p => new { p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot })
                .ToListAsync();
            var assegnati = turni.Select(t => (t.Data, t.Slot)).Distinct().ToList();
            var futuri = assegnati
                .Where(t => RichiesteTempo.FineSlot(t.Data, t.Slot) > qry.Istante)
                .OrderBy(t => RichiesteTempo.InizioSlot(t.Data, t.Slot))
                .ThenBy(t => t.Slot)
                .ToList();

            // Passando a chiamata la disponibilità si cancella: senza giorni disponibili ogni turno ha l'avviso.
            return futuri.Select(t =>
            {
                var avvisi = TuttiGliAvvisi(qry.Contratto, assegnati, t.Data, t.Slot)
                    .Select(a => a.Testo)
                    .Distinct()
                    .ToList();
                return new TurnoConAvvisoDTO { Data = t.Data, Slot = t.Slot, Avvisi = avvisi };
            }).Where(t => t.Avvisi.Count > 0).ToList();
        }

        // Riempie il valore e la spiegazione di una riga del modal, dopo che il suo stato è deciso.
        private static void Descrivi(RigaVincoloDTO riga, DatiContratto contratto,
            List<(DateOnly Data, Slot Slot)> turni, List<(DateOnly Data, Slot Slot)> inAttesa, DateOnly data,
            ISet<DateOnly> giorniDisponibili)
        {
            riga.Valore = riga.Stato switch
            {
                StatoVincolo.ConAvviso => riga.Avvisi.Count == 1 ? "1 avviso" : $"{riga.Avvisi.Count} avvisi",
                StatoVincolo.NonApplicabile => "Non applicabile",
                _ => "Nei limiti"
            };

            switch (riga.Tipo)
            {
                case TipoAvviso.OreSettimanali:
                    var ore = RegoleContrattuali.OreNellaSettimana(turni, data);
                    var oreConRichieste = RegoleContrattuali.OreNellaSettimana(turni.Concat(inAttesa), data);
                    riga.Valore = $"{ore} di {contratto.OreSettimanali} h confermate";
                    riga.Dettaglio = oreConRichieste == ore
                        ? $"Nessuna richiesta in attesa: con le richieste resterebbero {ore} h."
                        : $"Con le richieste in attesa sarebbero {oreConRichieste} h.";
                    break;
                case TipoAvviso.RiposoGiornaliero:
                    riga.Dettaglio = RegoleContrattuali.FraseRiposoGiornaliero(turni, data);
                    break;
                case TipoAvviso.TurniConsecutivi:
                    riga.Dettaglio = "Nessun turno di fila in questa settimana.";
                    break;
                case TipoAvviso.RiposoSettimanale:
                    riga.Dettaglio = RegoleContrattuali.FraseRiposoSettimanale(turni, data);
                    break;
                case TipoAvviso.UnTurnoAlGiorno:
                    // Un avviso per ogni turno del giorno: il valore e la spiegazione contano i giorni.
                    var giorniDoppi = RegoleContrattuali.GiorniConPiuTurni(turni, data);
                    riga.Valore = ValoreInGiorni(riga.Stato, giorniDoppi.Count);
                    riga.Dettaglio = RegoleContrattuali.FraseUnTurnoAlGiorno(turni, data);
                    return;
                case TipoAvviso.DisponibilitaNonDichiarata:
                    var giorniSenza = RegoleContrattuali.GiorniSenzaDisponibilita(turni, data, giorniDisponibili);
                    riga.Valore = ValoreInGiorni(riga.Stato, giorniSenza.Count);
                    riga.Dettaglio = RegoleContrattuali.FraseDisponibilita(turni, data, giorniDisponibili);
                    return;
                case TipoAvviso.LavoroNotturno:
                    riga.Dettaglio = riga.Stato == StatoVincolo.NonApplicabile
                        ? "Nessun turno 0–6 nel periodo: non è lavoratore notturno."
                        : $"Media entro {RegoleContrattuali.MediaNotturnaMassima} h nelle 24 sui 14 giorni.";
                    break;
                case TipoAvviso.StraordinariAnnui:
                    var limite = RegoleContrattuali.LimiteStraordinari(contratto.OreSettimanali.Value);
                    riga.Valore = $"{RegoleContrattuali.StraordinariNellAnno(contratto, turni, data.Year)} di {limite} h";
                    riga.Dettaglio = $"Limite del CCNL per l'orario a {contratto.OreSettimanali} h.";
                    break;
            }

            // Con un avviso la spiegazione è l'avviso stesso.
            if (riga.Avvisi.Count > 0)
                riga.Dettaglio = string.Join(" ", riga.Avvisi.Select(a => a + "."));
        }

        private static string ValoreInGiorni(StatoVincolo stato, int giorni) =>
            stato == StatoVincolo.NeiLimiti ? "Nei limiti" : giorni == 1 ? "1 avviso" : $"{giorni} avvisi";

        // Riposo di 11 ore e turni consecutivi, poi le regole su ore e riposi del contratto e, per chi è a chiamata,
        // un turno al giorno e disponibilità. Senza giorni disponibili un chiamato non ha dichiarato nulla.
        private static List<AvvisoContrattualeDTO> TuttiGliAvvisi(DatiContratto contratto,
            List<(DateOnly Data, Slot Slot)> turni, DateOnly data, Slot slot, ISet<DateOnly> giorniDisponibili = null)
        {
            var avvisi = RegoleContrattuali.Valuta(turni, data, slot)
                .Concat(RegoleContrattuali.ValutaOreERiposi(contratto, turni, data, slot));

            if (contratto.Tipo == TipoContratto.AChiamata)
                avvisi = avvisi.Concat(RegoleContrattuali.ValutaChiamato(turni, data, slot,
                    giorniDisponibili ?? new HashSet<DateOnly>()));

            return avvisi.ToList();
        }

        private static List<string> AvvisiStraordinariAnnui(DatiContratto contratto,
            List<(DateOnly Data, Slot Slot)> turni, DateOnly data)
        {
            if (contratto.Tipo != TipoContratto.AContratto)
                return new List<string>();

            var lunedi = data.InizioSettimana();
            var domenica = lunedi.FineSettimana();
            var avvisi = turni
                .Where(t => t.Data >= lunedi && t.Data <= domenica)
                .SelectMany(t => TuttiGliAvvisi(contratto, turni, t.Data, t.Slot))
                .Where(a => a.Tipo == TipoAvviso.StraordinariAnnui)
                .Select(a => a.Testo)
                .Distinct()
                .ToList();

            var straordinari = RegoleContrattuali.StraordinariNellAnno(contratto, turni, data.Year);
            var limite = RegoleContrattuali.LimiteStraordinari(contratto.OreSettimanali.Value);
            if (straordinari > limite && avvisi.Count == 0)
                avvisi.Add(RegoleContrattuali.TestoStraordinari(straordinari, data.Year, limite));

            return avvisi;
        }

        private static Task<DatiContratto> Contratto(PortPlannerDbContext db, Guid dipendenteId) =>
            db.Dipendenti
                .Where(d => d.Id == dipendenteId)
                .Select(d => new DatiContratto
                {
                    Tipo = d.TipoContratto,
                    OreSettimanali = d.OreSettimanali,
                    StraordinariPregressi = d.StraordinariPregressi,
                    AnnoStraordinariPregressi = d.AnnoStraordinariPregressi,
                    DataCambioContratto = d.DataCambioContratto
                })
                .SingleAsync();

        private static Task<Dictionary<Guid, DatiContratto>> Contratti(PortPlannerDbContext db, List<Guid> ids) =>
            db.Dipendenti.AsNoTracking()
                .Where(d => ids.Contains(d.Id))
                .Select(d => new
                {
                    d.Id,
                    Dati = new DatiContratto
                    {
                        Tipo = d.TipoContratto,
                        OreSettimanali = d.OreSettimanali,
                        StraordinariPregressi = d.StraordinariPregressi,
                        AnnoStraordinariPregressi = d.AnnoStraordinariPregressi,
                        DataCambioContratto = d.DataCambioContratto
                    }
                })
                .ToDictionaryAsync(d => d.Id, d => d.Dati);

        // Come per una persona sola, ma con una sola lettura. Chi non ha turni non compare.
        private static async Task<Dictionary<Guid, List<(DateOnly Data, Slot Slot)>>> TurniAssegnati(PortPlannerDbContext db, List<Guid> ids) =>
            (await db.AssegnazioniPersone.AsNoTracking()
                .Where(p => ids.Contains(p.DipendenteId) && p.NonSvolto == false)
                .Select(p => new { p.DipendenteId, p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot })
                .ToListAsync())
            .GroupBy(t => t.DipendenteId)
            .ToDictionary(g => g.Key, g => g.Select(t => (t.Data, t.Slot)).Distinct().ToList());

        // Si guardano i turni su ogni sito e ogni team, perché il vincolo è sulla persona (D22).
        // Si caricano tutti: un blocco può estendersi su più giorni e una finestra fissa lo taglierebbe.
        private static async Task<List<(DateOnly Data, Slot Slot)>> TurniAssegnati(PortPlannerDbContext db, Guid dipendenteId) =>
            (await db.AssegnazioniPersone
                .Where(p => p.DipendenteId == dipendenteId && p.NonSvolto == false)
                .Select(p => new { p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot })
                .ToListAsync())
            .Select(t => (t.Data, t.Slot))
            .Distinct()
            .ToList();

        private static async Task<List<(DateOnly Data, Slot Slot)>> TurniInAttesa(PortPlannerDbContext db, Guid dipendenteId, DateTimeOffset istante)
        {
            var richieste = await db.Richieste
                .Where(r => r.DipendenteId == dipendenteId && r.Stato == StatoRichiesta.InAttesa)
                .Select(r => new { r.Data, r.Slot })
                .ToListAsync();

            return richieste
                .Where(r => RichiesteTempo.InizioSlot(r.Data, r.Slot) > istante)
                .Select(r => (r.Data, r.Slot))
                .Distinct()
                .ToList();
        }
    }

    // Un avviso non blocca mai l'assegnazione: la gravità decide solo quanto in fondo finisce il candidato.
    public enum GravitaAvviso
    {
        Normale = 0,

        // Riservata a ferie, malattia e contratto scaduto: le regole di riposo e di turni consecutivi sono sempre Normale.
        Forte = 1
    }

    // Il tipo di regola contrattuale a cui si riferisce un avviso. Le regole nuove si aggiungono in fondo.
    public enum TipoAvviso
    {
        // Meno di 11 ore tra la fine di un blocco di lavoro e l'inizio del successivo.
        RiposoGiornaliero = 0,

        // Due o più slot di fila (12 ore o più di lavoro continuo), anche a cavallo di mezzanotte.
        TurniConsecutivi = 1,

        // Più ore nella settimana (lunedì-domenica) di quelle previste dal contratto.
        OreSettimanali = 2,

        // Straordinari dell'anno oltre il limite: 300 h con 36 ore, 250 h con 38.
        StraordinariAnnui = 3,

        // Meno di 2 riposi in 14 giorni, oppure più di 10 giorni di lavoro di fila.
        RiposoSettimanale = 4,

        // Chi lavora di notte supera in media le 8 ore nelle 24.
        LavoroNotturno = 5,

        // A chiamata: più di un turno nello stesso giorno.
        UnTurnoAlGiorno = 6,

        // A chiamata: il giorno del turno non è tra quelli in cui ha dichiarato di essere disponibile.
        DisponibilitaNonDichiarata = 7,

        // A chiamata: il turno inizia tra meno di 24 ore da quando viene assegnato.
        PreavvisoBreve = 8,

        // Ferie, permesso o malattia approvati nel giorno del turno. Gravità forte.
        Assenza = 9,

        // Contratto scaduto o non ancora iniziato nel giorno del turno. Gravità forte.
        ContrattoNonValido = 10
    }
}
