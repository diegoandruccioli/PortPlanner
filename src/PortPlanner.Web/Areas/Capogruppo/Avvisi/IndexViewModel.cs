using System;
using System.Collections.Generic;
using System.Linq;
using PortPlanner.Services.Avvisi;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Capogruppo.Avvisi
{
    public class IndexViewModel
    {
        public DateOnly Oggi { get; set; }
        public string Filtro { get; set; }
        public bool SoloNonLetti => string.Equals(Filtro, "non-letti", StringComparison.OrdinalIgnoreCase);
        public int TotaleNonLetti { get; set; }
        public int TotaleTutti { get; set; }
        public List<AvvisoCardViewModel> Avvisi { get; set; } = new();

        // I due conteggi vogliono tutti gli avvisi: il filtro si applica dopo.
        public AvvisiQuery ToAvvisiQuery(Guid capogruppoId) => new() { CapogruppoId = capogruppoId };

        public void SetAvvisi(List<AvvisoDTO> avvisi, DateOnly oggi, Func<string, Guid?> leggiBarcaId)
        {
            var nonLetti = avvisi.Where(avviso => !avviso.Letto).ToList();

            Oggi = oggi;
            TotaleNonLetti = nonLetti.Count;
            TotaleTutti = avvisi.Count;
            Avvisi = (SoloNonLetti ? nonLetti : avvisi)
                .Select(avviso => new AvvisoCardViewModel
                {
                    Avviso = avviso,
                    VediBarca = leggiBarcaId(avviso.Link).HasValue
                })
                .ToList();
        }

        public string FormattaIstante(DateTimeOffset istante) => istante.FormattaIstante(Oggi);

        public static string IconaPerTipo(TipoAvvisoInformativo tipo) => tipo switch
        {
            TipoAvvisoInformativo.TeamInseritoInBarcaGestita => "fa-solid fa-people-group",
            TipoAvvisoInformativo.SlotSegnatoNonLavorativo => "fa-solid fa-ban",
            TipoAvvisoInformativo.MembroSpostatoNelTeam => "fa-solid fa-people-arrows-left-right",
            TipoAvvisoInformativo.MembroRimossoDalTeam => "fa-solid fa-user-minus",
            TipoAvvisoInformativo.CambioTeamGestore => "fa-solid fa-ship",
            TipoAvvisoInformativo.VincoloContrattualeViolato => "fa-solid fa-triangle-exclamation",
            TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot => "fa-solid fa-people-group",
            TipoAvvisoInformativo.AssenzaConTurniDaCoprire => "fa-solid fa-notes-medical",
            TipoAvvisoInformativo.EsitoRichiesta => "fa-solid fa-circle-info",
            TipoAvvisoInformativo.CambioContratto => "fa-solid fa-file-contract",
            TipoAvvisoInformativo.MembroAggiuntoAlTeam => "fa-solid fa-user-plus",
            TipoAvvisoInformativo.TeamGestoreAssegnato => "fa-solid fa-anchor",
            TipoAvvisoInformativo.TeamGestoreRimosso => "fa-solid fa-right-from-bracket",
            _ => "fa-regular fa-bell"
        };
    }

    public class AvvisoCardViewModel
    {
        public AvvisoDTO Avviso { get; set; }
        public bool VediBarca { get; set; }
    }

    public class RipristinaAvvisiSnapshot
    {
        public Guid CapogruppoId { get; set; }
        public List<Guid> AvvisoIds { get; set; } = new();
    }
}
