using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Shared;

namespace PortPlanner.Services.Richieste
{
    public class RichiestaQuery
    {
        public Guid RichiestaId { get; set; }
    }

    public partial class RichiesteService
    {
        public Task<RichiestaDTO> Query(RichiestaQuery qry) =>
            _dbContext.Richieste
                .AsNoTracking()
                .Where(r => r.Id == qry.RichiestaId)
                .Select(r => new RichiestaDTO
                {
                    Id = r.Id,
                    DipendenteId = r.DipendenteId ?? r.DipendenteIdStorico ?? Guid.Empty,
                    BarcaId = r.BarcaId,
                    Data = r.Data,
                    Slot = r.Slot,
                    Ruolo = r.Ruolo,
                    TeamRichiedenteId = r.TeamRichiedenteId,
                    TeamRichiedenteIdStorico = r.TeamRichiedenteIdStorico == Guid.Empty
                        ? (r.TeamRichiedenteId ?? Guid.Empty)
                        : r.TeamRichiedenteIdStorico,
                    TeamRichiedenteNomeStorico = r.TeamRichiedenteNomeStorico ?? (r.TeamRichiedente == null ? null : r.TeamRichiedente.Nome),
                    RichiedenteId = r.RichiedenteId.GetValueOrDefault(),
                    DestinatarioId = r.DestinatarioId.GetValueOrDefault(),
                    Stato = r.Stato,
                    DecisoreId = r.DecisoreId,
                    DecisaIl = r.DecisaIl,
                    DecisioneId = r.DecisioneId,
                    AssegnazionePersonaId = r.AssegnazionePersonaId,
                    AssegnazionePersonaIdStorico = r.AssegnazionePersonaIdStorico ?? r.AssegnazionePersonaId,
                    AssegnazioneDipendenteIdStorico = r.AssegnazionePersonaIdStorico.HasValue
                        ? r.AssegnazioneDipendenteIdStorico
                        : r.AssegnazionePersona == null ? null : r.AssegnazionePersona.DipendenteId
                })
                .SingleAsync();
    }
}
