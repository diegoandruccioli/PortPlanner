using System;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Areas
{
    public record LiveSitoViewModel(LiveSitoDTO Live, bool IlTuoTeam = false, Guid? BarcaDaPianificare = null);
}
