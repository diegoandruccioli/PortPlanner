using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using PortPlanner.Web.SignalR.Hubs;
using PortPlanner.Web.SignalR.Hubs.Events;

namespace PortPlanner.Web.SignalR
{
    public class SignalrPublishDomainEvents : IPublishDomainEvents
    {
        private readonly IHubContext<PortPlannerHub, IPortPlannerClientEvent> _hub;

        public SignalrPublishDomainEvents(IHubContext<PortPlannerHub, IPortPlannerClientEvent> hub)
        {
            _hub = hub;
        }

        public Task Publish(object evnt) =>
            evnt switch
            {
                HomeAggiornataEvent => Task.WhenAll(
                    new[] { GruppiHub.Supervisori, GruppiHub.Capogruppi }
                        .Select(gruppo => _hub.Clients.Group(gruppo).HomeAggiornata())),
                AvvisiCambiatiEvent => _hub.Clients.Group(GruppiHub.Capogruppi).AvvisiCambiati(),
                NotificheCambiateEvent e => _hub.Clients.Group(GruppiHub.Dipendente(e.DipendenteId))
                    .NotificheCambiate(e.NotificaIds, e.NonLette),
                _ => throw new ArgumentException($"Evento sconosciuto: {evnt?.GetType().FullName ?? "null"}")
            };
    }
}
