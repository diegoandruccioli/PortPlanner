using System;
using System.Collections.Generic;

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
        public NotificheCambiateEvent(Guid dipendenteId, IReadOnlyCollection<Guid> notificaIds, int nonLette)
        {
            DipendenteId = dipendenteId;
            NotificaIds = notificaIds;
            NonLette = nonLette;
        }

        public Guid DipendenteId { get; }
        public IReadOnlyCollection<Guid> NotificaIds { get; }
        public int NonLette { get; }
    }
}
