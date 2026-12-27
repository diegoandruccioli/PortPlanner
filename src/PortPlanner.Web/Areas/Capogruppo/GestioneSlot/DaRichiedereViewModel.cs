using System.Collections.Generic;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas.Capogruppo
{
    public class DaRichiedereViewModel
    {
        public List<CandidatoDaRichiedereDTO> Candidati { get; set; }

        public void SetCandidati(List<CandidatoDaRichiedereDTO> candidati) => Candidati = candidati;
    }
}
