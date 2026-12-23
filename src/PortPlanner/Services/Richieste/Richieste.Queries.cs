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

    public class RichiestaDTO
    {
        public Guid Id { get; set; }
        public Guid DipendenteId { get; set; }
        public Guid BarcaId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
        public Ruolo Ruolo { get; set; }
        public Guid? TeamRichiedenteId { get; set; }
        public Guid TeamRichiedenteIdStorico { get; set; }
        public string TeamRichiedenteNomeStorico { get; set; }
        public Guid RichiedenteId { get; set; }
        public Guid DestinatarioId { get; set; }
        public StatoRichiesta Stato { get; set; }
        public Guid? DecisoreId { get; set; }
        public DateTimeOffset? DecisaIl { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public Dictionary<Guid, List<Guid>> NotifichePerDipendente { get; set; } = new();
        public Guid? DecisioneId { get; set; }
        public Guid? AssegnazionePersonaId { get; set; }
        public Guid? AssegnazionePersonaIdStorico { get; set; }
        public Guid? AssegnazioneDipendenteIdStorico { get; set; }
        public List<string> Avvisi { get; set; } = new();
    }

    public class RichiestaScadutaDTO
    {
        public Guid Id { get; set; }
        public Guid RichiedenteId { get; set; }
        public Guid DestinatarioId { get; set; }
        public DateOnly Data { get; set; }
        public Slot Slot { get; set; }
    }

    public class ScadiRichiesteDTO
    {
        public List<RichiestaScadutaDTO> Richieste { get; set; } = new();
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
