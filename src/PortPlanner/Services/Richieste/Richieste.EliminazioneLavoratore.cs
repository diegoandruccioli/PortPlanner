using System;
using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Services
{
    public partial class PortPlannerDbContext
    {
        internal IQueryable<Richiesta> RichiesteDelLavoratore(Guid dipendenteId, Guid utenteId) =>
            Richieste.Where(r => r.DipendenteId == dipendenteId || r.RichiedenteId == utenteId ||
                r.DestinatarioId == utenteId || r.DecisoreId == utenteId);

        internal static bool DaAnnullarePerEliminazione(Richiesta r, Guid dipendenteId, Guid utenteId) =>
            r.Stato == StatoRichiesta.InAttesa &&
            (r.DipendenteId == dipendenteId || r.RichiedenteId == utenteId || r.DestinatarioId == utenteId);

        internal static void ScollegaLavoratore(Richiesta r, Guid dipendenteId, Guid utenteId)
        {
            if (DaAnnullarePerEliminazione(r, dipendenteId, utenteId))
                r.Stato = StatoRichiesta.Annullata;
            if (r.DipendenteId == dipendenteId)
            {
                r.DipendenteIdStorico ??= dipendenteId;
                r.DipendenteId = null;
                r.Dipendente = null;
            }
            if (r.RichiedenteId == utenteId)
            {
                r.RichiedenteId = null;
                r.Richiedente = null;
            }
            if (r.DestinatarioId == utenteId)
            {
                r.DestinatarioId = null;
                r.Destinatario = null;
            }
            if (r.DecisoreId == utenteId)
            {
                r.DecisoreId = null;
                r.Decisore = null;
            }
        }
    }
}
