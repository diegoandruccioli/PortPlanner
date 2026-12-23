using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Services.Validazione
{
    // Le regole di chi è a chiamata: un turno al giorno e disponibilità dichiarata. Il preavviso vale per tutti.
    // Sono regole del cliente, non di legge: producono avvisi, mai blocchi.
    public static partial class RegoleContrattuali
    {
        public const int OreDiPreavviso = 24;

        // Un turno al giorno e disponibilità dichiarata. Si applica anche se il turno è già tra quelli esistenti.
        // I giorni disponibili sono solo quelli con la disponibilità accesa: senza riga, o con la riga spenta,
        // il giorno non è dichiarato.
        public static List<AvvisoContrattualeDTO> ValutaChiamato(IEnumerable<(DateOnly Data, Slot Slot)> turniEsistenti,
            DateOnly data, Slot slot, ISet<DateOnly> giorniDisponibili)
        {
            var avvisi = new List<AvvisoContrattualeDTO>();

            var altriDelGiorno = turniEsistenti
                .Where(t => t.Data == data && t.Slot != slot)
                .Select(t => t.Slot)
                .Distinct()
                .OrderBy(s => s)
                .ToList();
            if (altriDelGiorno.Count > 0)
            {
                var fasce = string.Join(" e ", altriDelGiorno.Select(s => $"{s.OraInizio()}–{s.OraFine()}"));
                avvisi.Add(NuovoAvviso(TipoAvviso.UnTurnoAlGiorno,
                    $"Secondo turno il {data.GiornoMese()}: a chiamata ne vale 1 (c'è già il {fasce})"));
            }

            if (!giorniDisponibili.Contains(data))
                avvisi.Add(NuovoAvviso(TipoAvviso.DisponibilitaNonDichiarata,
                    $"Non ha dichiarato la disponibilità per il {data.GiornoMese()}"));

            return avvisi;
        }

        // Per il dipendente conta l'istante storico, anche se il turno è già iniziato.
        public static bool MostraPreavvisoBreve(DateOnly data, Slot slot, DateTimeOffset? assegnatoIl, DateTimeOffset adesso) =>
            assegnatoIl is { } istante && adesso < RichiesteTempo.FineSlot(data, slot)
            && ValutaPreavviso(data, slot, istante) != null;

        public static AvvisoContrattualeDTO ValutaPreavviso(DateOnly data, Slot slot, DateTimeOffset istante)
        {
            if (RichiesteTempo.InizioSlot(data, slot) - istante >= TimeSpan.FromHours(OreDiPreavviso))
                return null;

            return NuovoAvviso(TipoAvviso.PreavvisoBreve,
                $"Preavviso breve: il turno {Descrivi(data, slot)} ha meno di {OreDiPreavviso} ore di preavviso");
        }
    }
}
