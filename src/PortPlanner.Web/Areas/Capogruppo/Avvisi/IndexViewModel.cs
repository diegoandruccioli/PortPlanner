using System;
using System.Collections.Generic;
using System.Globalization;
using PortPlanner.Domain;
using PortPlanner.Services.Avvisi;

namespace PortPlanner.Web.Areas.Capogruppo.Avvisi
{
    public class IndexViewModel
    {
        private static readonly CultureInfo CulturaItaliana = CultureInfo.GetCultureInfo("it-IT");

        public DateOnly Oggi { get; set; }
        public bool SoloNonLetti { get; set; }
        public int TotaleNonLetti { get; set; }
        public int TotaleTutti { get; set; }
        public List<AvvisoCardViewModel> Avvisi { get; set; } = new();

        public string FormattaIstante(DateTimeOffset istante)
        {
            var locale = istante.ToLocalTime();
            var data = DateOnly.FromDateTime(locale.Date);
            if (data == Oggi)
                return $"Oggi {locale:HH:mm}";
            if (data == Oggi.AddDays(-1))
                return $"Ieri {locale:HH:mm}";
            return locale.ToString("ddd d MMM HH:mm", CulturaItaliana);
        }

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
