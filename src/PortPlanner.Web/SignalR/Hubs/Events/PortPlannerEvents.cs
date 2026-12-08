using System;

namespace PortPlanner.Web.SignalR.Hubs.Events
{
    public sealed class HomeAggiornataEvent
    {
    }

    public sealed class AvvisiCambiatiEvent
    {
    }

    public sealed class NotificheCambiateEvent
    {
        public NotificheCambiateEvent(Guid dipendenteId)
        {
            DipendenteId = dipendenteId;
        }

        public Guid DipendenteId { get; }
    }
}
