using System;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas
{
    public class LiveSitoViewModel
    {
        public LiveSitoDTO Live { get; set; }
        public bool IlTuoTeam { get; set; }
        public Guid? BarcaDaPianificare { get; set; }
    }
}
