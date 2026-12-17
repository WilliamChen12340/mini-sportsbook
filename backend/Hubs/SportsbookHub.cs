using Microsoft.AspNetCore.SignalR;

namespace MiniSportsbook.Api.Hubs;

/// <summary>
/// SignalR Hub for real-time market updates (odds changes, market lock/unlock, settlement, demo reset).
/// </summary>
public class SportsbookHub : Hub
{
}
