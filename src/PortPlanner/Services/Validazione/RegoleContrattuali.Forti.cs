using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Services.Validazione
{
    // Quello che serve sapere di una persona per gli avvisi forti: il periodo del contratto e le assenze approvate.
    public record ValiditaPersona(DateOnly Inizio, DateOnly? Fine, IReadOnlyList<AssenzaDelGiornoDTO> Assenze);

    // Gli avvisi forti: ferie, permesso, malattia e contratto scaduto o non ancora iniziato. Come gli altri non
    // bloccano mai, ma mettono il candidato in fondo all'elenco e chiedono una conferma.
    public static partial class RegoleContrattuali
    {
        // Con turnoAssegnato il testo dell'assenza dice che il turno è scoperto: la persona c'è già dentro.
        public static List<AvvisoContrattualeDTO> ValutaValidita(ValiditaPersona validita, DateOnly data, bool turnoAssegnato)
        {
            var avvisi = new List<AvvisoContrattualeDTO>();

            if (validita.Fine < data)
                avvisi.Add(NuovoAvvisoForte(TipoAvviso.ContrattoNonValido,
                    $"Contratto scaduto il {validita.Fine.Value.GiornoMese()}"));
            if (validita.Inizio > data)
                avvisi.Add(NuovoAvvisoForte(TipoAvviso.ContrattoNonValido,
                    $"Contratto non ancora iniziato: parte il {validita.Inizio.GiornoMese()}"));

            // Una sola assenza per giorno, come nelle altre schermate: prima la malattia, poi la più lunga.
            var assenza = validita.Assenze
                .Where(a => a.Dal <= data && a.Al >= data)
                .OrderByDescending(a => a.Tipo == TipoAssenza.Malattia)
                .ThenByDescending(a => a.Al)
                .FirstOrDefault();
            if (assenza != null)
            {
                var testo = $"In {assenza.Tipo.ToString().ToLowerInvariant()} {assenza.Periodo}";
                avvisi.Add(NuovoAvvisoForte(TipoAvviso.Assenza, turnoAssegnato ? $"{testo} · turno scoperto" : testo));
            }

            return avvisi;
        }

        private static AvvisoContrattualeDTO NuovoAvvisoForte(TipoAvviso tipo, string testo) =>
            new AvvisoContrattualeDTO { Tipo = tipo, Gravita = GravitaAvviso.Forte, Testo = testo };
    }
}
