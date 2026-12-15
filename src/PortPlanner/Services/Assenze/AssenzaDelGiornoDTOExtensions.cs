using System.Collections.Generic;
using System.Linq;
using PortPlanner.Domain;

namespace PortPlanner.Services.Assenze
{
    public static class AssenzaDelGiornoDTOExtensions
    {
        // Se lo stesso giorno una persona ha più di un'assenza ne vale una sola: prima la malattia,
        // poi quella che finisce più tardi. Vuoto se non ce ne sono.
        public static AssenzaDelGiornoDTO Prevalente(this IEnumerable<AssenzaDelGiornoDTO> assenze) =>
            assenze
                .OrderByDescending(a => a.Tipo == TipoAssenza.Malattia)
                .ThenByDescending(a => a.Al)
                .FirstOrDefault();
    }
}
