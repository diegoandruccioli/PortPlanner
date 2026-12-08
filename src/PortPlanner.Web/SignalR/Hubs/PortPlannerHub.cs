using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace PortPlanner.Web.SignalR.Hubs
{
    public interface IPortPlannerClientEvent
    {
        Task HomeAggiornata();
        Task AvvisiCambiati();
        Task NotificheCambiate();
    }

    [Authorize]
    public class PortPlannerHub : Hub<IPortPlannerClientEvent>
    {
        public override async Task OnConnectedAsync()
        {
            foreach (var gruppo in GruppiHub.Per(Context.User))
                await Groups.AddToGroupAsync(Context.ConnectionId, gruppo);

            await base.OnConnectedAsync();
        }
    }
}
