using System;
using System.Collections.Generic;
using PortPlanner.Domain;

namespace PortPlanner.Infrastructure
{
    public partial class DataGenerator
    {
        // Il seed include ferie, permesso, malattia e assenze con esiti diversi per la demo.
        private static List<Assenza> CreaAssenze(Organico organico, DateOnly oggi)
        {
            // I giorni dell'assenza di Anna sono offset da oggi, inclusi, non giorni fissi della settimana.
            var istanteDecisione = new DateTimeOffset(oggi.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

            return new List<Assenza>
            {
                new()
                {
                    Dipendente = organico.Persone["Anna Conti"],
                    Tipo = TipoAssenza.Ferie,
                    Dal = oggi.AddDays(2),
                    Al = oggi.AddDays(4),
                    Motivo = "Ferie programmate",
                    Stato = StatoAssenza.Approvata,
                    Decisore = organico.Supervisore,
                    DecisaIl = istanteDecisione
                },
                new()
                {
                    Dipendente = organico.Persone["Anna Conti"],
                    Tipo = TipoAssenza.Ferie,
                    Dal = oggi.AddDays(12),
                    Al = oggi.AddDays(13),
                    Motivo = "Ferie richieste",
                    Stato = StatoAssenza.InAttesa
                },
                new()
                {
                    Dipendente = organico.Persone["Sara Fontana"],
                    Tipo = TipoAssenza.Permesso,
                    Dal = oggi.AddDays(6),
                    Al = oggi.AddDays(6),
                    Motivo = "Impegno personale",
                    Stato = StatoAssenza.InAttesa
                },
                new()
                {
                    Dipendente = organico.Persone["Marco Bruno"],
                    Tipo = TipoAssenza.Malattia,
                    Dal = oggi.AddDays(8),
                    Al = oggi.AddDays(9),
                    Motivo = "Malattia",
                    Stato = StatoAssenza.Approvata,
                    Decisore = organico.Supervisore,
                    DecisaIl = istanteDecisione
                },
                new()
                {
                    Dipendente = organico.Persone["Giorgio Neri"],
                    Tipo = TipoAssenza.Ferie,
                    Dal = oggi.AddDays(10),
                    Al = oggi.AddDays(10),
                    Stato = StatoAssenza.Rifiutata,
                    MotivoRifiuto = "Periodo non disponibile",
                    Decisore = organico.Supervisore,
                    DecisaIl = istanteDecisione
                }
            };
        }
    }
}
