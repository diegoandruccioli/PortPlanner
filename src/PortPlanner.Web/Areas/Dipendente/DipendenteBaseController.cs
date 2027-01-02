using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Web.Areas.Dipendente
{
    // Base dell'area Dipendente: chi ha un altro profilo viene respinto.
    [Area("Dipendente")]
    [Authorize(Roles = Profili.Dipendente)]
    public partial class DipendenteBaseController : AuthenticatedBaseController
    {
        public const string SnapshotDisponibilitaTempDataKey = "DipendenteSnapshotDisponibilita";
        public const string SnapshotPreferenzeTempDataKey = "DipendenteSnapshotPreferenze";
        public const string SnapshotNotificheLetteTempDataKey = "DipendenteSnapshotNotificheLette";
    }
}
