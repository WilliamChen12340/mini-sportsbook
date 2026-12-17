using MiniSportsbook.Api.Models;

namespace MiniSportsbook.Api.Services;

public interface IBettingService
{
    Task<List<Match>> GetMatchesAsync();
    Task<User> GetUserAsync(int userId);
    Task<User> TopUpAsync(int userId, decimal amount);
    Task<BetResponse> PlaceBetAsync(PlaceBetRequest request);
    Task<List<BetResponse>> GetUserBetsAsync(int userId);
    Task<Match> UpdateOddsAsync(int matchId, UpdateOddsRequest request);
    Task<object> SettleMatchAsync(int matchId, SettleMatchRequest request);
    Task<List<HotMatchReportDto>> GetHotMatchReportsAsync();
    Task<object> ResetDemoDataAsync();
}
